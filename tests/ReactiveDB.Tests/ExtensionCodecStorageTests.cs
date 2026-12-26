// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that application values survive journal replay, checkpoints and codec changes.</summary>
public sealed class ExtensionCodecStorageTests
{
    /// <summary>Newer payload version.</summary>
    private const int Newer = 2;

    /// <summary>Table used by most cases.</summary>
    private const string Create = "CREATE TABLE t (id INTEGER PRIMARY KEY, v app_money, n INTEGER)";

    /// <summary>Two amounts and one null.</summary>
    private const string Insert = "INSERT INTO t VALUES (1, 'EUR 5', 10), (2, 'USD -7', 20), (3, NULL, 30)";

    /// <summary>Ordered projection of the amounts.</summary>
    private const string Read = "SELECT id, CAST(v AS VARCHAR) AS v, n FROM t ORDER BY id";

    /// <summary>Projection without amounts.</summary>
    private const string Plain = "SELECT id, n FROM t ORDER BY id";

    /// <summary>Restores values from the journal and from each checkpoint layout.</summary>
    /// <param name="layout">Checkpoint layout, or zero to use only the journal.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    public async Task ValuesSurviveJournalAndCheckpoint(int layout)
    {
        const int paged = 2;
        using var file = new CodecDatabase();
        await using (var database = await file.OpenAsync(new CodecMoneyCodec()))
        {
            _ = await database.ExecuteSqlAsync(Create, CancellationToken.None);
            _ = await database.ExecuteSqlAsync(Insert, CancellationToken.None);
            _ = await database.ExecuteSqlAsync("UPDATE t SET v = 'GBP 9' WHERE id = 3", CancellationToken.None);
            await (layout switch
            {
                0 => ValueTask.CompletedTask,
                1 => database.CheckpointAsync(CancellationToken.None),
                paged => database.CheckpointPagedAsync(CancellationToken.None),
                _ => database.CheckpointFormat3Async(CancellationToken.None),
            });
        }

        await using var reopened = await file.OpenAsync(new CodecMoneyCodec());
        await Assert.That(await TextAsync(reopened, Read)).IsEqualTo("1,EUR 5,10;2,USD -7,20;3,GBP 9,30");
        var row = await reopened.Current.QuerySql("SELECT v FROM t WHERE id = 1", CancellationToken.None).SingleAsync();
        var value = await Assert.That(row["v"]).IsTypeOf<ExtensionValue>();
        const int amount = 5;
        await Assert.That(value!.Value).IsEqualTo(new CodecMoney(amount, "EUR"));
        await Assert.That(async () => await reopened.ExecuteSqlAsync("INSERT INTO t VALUES (4, 'bad', 1)", CancellationToken.None)).Throws<FormatException>();
    }

    /// <summary>Opens without the codec, keeps the bytes through mutations and checkpoints, and fails only when a value is read.</summary>
    /// <param name="older">Whether an older codec is registered instead of none.</param>
    /// <param name="checkpoint">Whether the values come from a checkpoint instead of the journal.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task UnavailableValuesStayStored(bool older, bool checkpoint)
    {
        using var file = new CodecDatabase();
        await file.RunAsync(new CodecMoneyCodec(Newer), Create, Insert);
        if (checkpoint)
        {
            await file.CheckpointAsync(new CodecMoneyCodec(Newer));
        }

        ExtensionCodec[] codecs = older ? [new CodecMoneyCodec()] : [];
        await file.CheckpointAsync(codecs);
        var envelopes = await file.EnvelopesAsync();
        const int rows = 2;
        await Assert.That(envelopes.Length).IsEqualTo(rows);
        await Assert.That(envelopes[0]).Contains("\"app_money\",\"version\":2,");
        await using (var database = await file.OpenAsync(codecs))
        {
            var error = await Assert.That(async () => await TextAsync(database, Read)).Throws<ExtensionCodecUnavailableException>();
            await Assert.That(error!.CodecName).IsEqualTo("app_money");
            await Assert.That(error.StoredVersion).IsEqualTo(Newer);
            await Assert.That(error.RegisteredVersion).IsEqualTo(older ? 1 : null);
            var used = await Assert.That(async () => await TextAsync(database, "SELECT id FROM t WHERE v = v")).Throws<ExtensionCodecUnavailableException>();
            await Assert.That(SqlDiagnostic.Get(used!)!.Code).IsEqualTo("SQL_CODEC");
            await Assert.That(await TextAsync(database, Plain)).IsEqualTo("1,10;2,20;3,30");
            foreach (var sql in Mutations())
            {
                _ = await database.ExecuteSqlAsync(sql, CancellationToken.None);
            }

            await Assert.That(async () => await database.ExecuteSqlAsync("UPDATE t SET total = 0 WHERE v IS NULL", CancellationToken.None))
                .Throws<ExtensionCodecUnavailableException>();
        }

        await file.CheckpointAsync(codecs);
        await Assert.That(await file.EnvelopesAsync()).IsEquivalentTo(envelopes);
        await using var restored = await file.OpenAsync(new CodecMoneyCodec(Newer));
        await Assert.That(await TextAsync(restored, "SELECT id, CAST(v AS VARCHAR) AS v, total, note FROM t ORDER BY id"))
            .IsEqualTo("1,EUR 5,14,x;2,USD -7,24,x;4,,40,x");
    }

    /// <summary>Runs queries that never use the unavailable column.</summary>
    /// <param name="sql">Query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT max(id) AS x FROM t")]
    [Arguments("SELECT (SELECT max(id) FROM t) AS x")]
    [Arguments("SELECT a.id FROM t a JOIN t b ON a.id = b.n WHERE a.id = 9")]
    [Arguments("SELECT t.id FROM t JOIN (SELECT 1 AS id) s ON s.id = t.id")]
    [Arguments("SELECT id FROM (SELECT * FROM t) s ORDER BY id")]
    [Arguments("WITH c AS (SELECT * FROM t) SELECT id FROM c")]
    [Arguments("WITH c AS MATERIALIZED (SELECT * FROM t) SELECT id FROM c")]
    [Arguments("SELECT id, row_number() OVER (ORDER BY id) AS r FROM t")]
    [Arguments("SELECT id FROM t WHERE EXISTS (SELECT 1 FROM t u WHERE u.id = t.id)")]
    [Arguments("SELECT id FROM t WHERE id IN (SELECT id FROM t)")]
    [Arguments("SELECT id FROM w ORDER BY id")]
    [Arguments("SELECT id FROM t UNION SELECT n FROM t")]
    [Arguments("SELECT id, count(*) AS c FROM t GROUP BY id")]
    [Arguments("SELECT DISTINCT id FROM t")]
    [Arguments("SELECT id FROM t ORDER BY n LIMIT 1")]
    [Arguments("SELECT t.id FROM t LEFT JOIN t u USING (id)")]
    [Arguments("SELECT id, row_number() OVER (ORDER BY id) AS r FROM t QUALIFY r = 1")]
    [Arguments("SELECT id FROM (SELECT id, v FROM t) s")]
    [Arguments("SELECT x.id FROM t, LATERAL (SELECT t.id AS id) x")]
    [Arguments("SELECT id FROM t SEMI JOIN (SELECT 1 AS id) s USING (id)")]
    [Arguments("SELECT grouping(id) AS g, sum(n) AS n FROM t GROUP BY ROLLUP (id)")]
    [Arguments("SELECT sum(n) OVER (PARTITION BY id) AS n FROM t")]
    [Arguments("SELECT id FROM t TABLESAMPLE 100 PERCENT")]
    [Arguments("SELECT * EXCLUDE (v) FROM t")]
    [Arguments("SELECT count(*) AS c FROM (SELECT * FROM t) s")]
    [Arguments("SELECT count(*) AS c FROM t a CROSS JOIN t b")]
    [Arguments("SELECT id FROM (SELECT * FROM (SELECT *, n AS m FROM t)) s")]
    [Arguments("SELECT id FROM (SELECT v, id FROM t UNION ALL SELECT v, id FROM t) s ORDER BY id")]
    [Arguments("SELECT id FROM (SELECT * FROM t ORDER BY id LIMIT 2) s")]
    [Arguments("SELECT id FROM (SELECT * FROM t JOIN t u USING (id)) s")]
    [Arguments("SELECT id FROM (SELECT * FROM t WHERE n > 10) s")]
    [Arguments("SELECT s.id FROM (SELECT id, CAST(v AS VARCHAR) AS x FROM t) s")]
    [Arguments("SELECT n FROM (SELECT v, n FROM t UNION ALL SELECT v, CAST(n AS BIGINT) AS n FROM t) s")]
    public async Task QueriesWithoutTheValueSucceed(string sql)
    {
        using var file = new CodecDatabase();
        await file.RunAsync(new CodecMoneyCodec(), Create, Insert, "CREATE VIEW w AS SELECT * FROM t");
        await using var expected = await file.OpenAsync(new CodecMoneyCodec());
        var text = await TextAsync(expected, sql);
        await expected.DisposeAsync();
        await using var database = await file.OpenAsync();
        await Assert.That(await TextAsync(database, sql)).IsEqualTo(text);
    }

    /// <summary>Returns the readable columns of rows with unavailable values.</summary>
    /// <param name="sql">Projection.</param>
    /// <param name="expected">Readable identifier.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT v FROM t WHERE id = 1", null)]
    [Arguments("SELECT v, id FROM t WHERE id = 1", 1)]
    [Arguments("SELECT id, v FROM t WHERE id = 1", 1)]
    [Arguments("SELECT id, v, n FROM t WHERE id = 1", 1)]
    [Arguments("SELECT n, id, v, v AS w FROM t WHERE id = 1", 1)]
    [Arguments("SELECT id + 1 AS x, id, v FROM t WHERE id = 1", 1)]
    [Arguments("SELECT id * 2 AS id, v FROM t WHERE id = 1", 2)]
    public async Task OnlyReadingTheColumnFails(string sql, int? expected)
    {
        using var file = new CodecDatabase();
        await file.RunAsync(new CodecMoneyCodec(), Create, Insert);
        await using var database = await file.OpenAsync();
        var row = await database.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row.GetValueOrDefault("id")).IsEqualTo(expected);
        await Assert.That(row.ContainsKey("v")).IsTrue();
        await Assert.That(() => row["v"]).Throws<ExtensionCodecUnavailableException>();
        await Assert.That(() => row.TryGetValue("v", out _)).Throws<ExtensionCodecUnavailableException>();
        await Assert.That(() => string.Join(',', row.Values)).Throws<ExtensionCodecUnavailableException>();
        await Assert.That(() => string.Join(',', row)).Throws<ExtensionCodecUnavailableException>();
    }

    /// <summary>Reads an older version with a newer codec and rewrites only replaced values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NewerCodecReadsOlderValues()
    {
        using var file = new CodecDatabase();
        await file.RunAsync(new CodecMoneyCodec(), Create, Insert);
        await file.RunAsync(new CodecMoneyCodec(Newer), "UPDATE t SET n = 11 WHERE id = 1", "UPDATE t SET v = 'USD 8' WHERE id = 2", "INSERT INTO t VALUES (4, 'EUR 5', 40)");
        await using var database = await file.OpenAsync(new CodecMoneyCodec(Newer));
        await Assert.That(await TextAsync(database, Read)).IsEqualTo("1,EUR 5,11;2,USD 8,20;3,,30;4,EUR 5,40");
        await Assert.That(await TextAsync(database, "SELECT CAST(v AS VARCHAR) AS v, count(*) AS c FROM t WHERE v = CAST('EUR 5' AS app_money) GROUP BY v")).IsEqualTo("EUR 5,2");
        await database.CheckpointAsync(CancellationToken.None);
        var envelopes = await file.EnvelopesAsync();
        var versions = Array.ConvertAll(envelopes, static text => text.Contains("\"version\":2,", StringComparison.Ordinal));
        await Assert.That(versions).IsEquivalentTo([false, true, true]);
    }

    /// <summary>Rejects a corrupt payload when its codec is registered and leaves the file unchanged.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CorruptPayloadIsRejected()
    {
        using var file = new CodecDatabase();
        await file.RunAsync(new CodecMoneyCodec(), Create, Insert);
        await file.CheckpointAsync(new CodecMoneyCodec());
        await file.RewriteAsync(static json => json.Replace("\"payload\":\"", "\"payload\":\"AAAA", StringComparison.Ordinal));
        var before = await File.ReadAllBytesAsync(file.Path, CancellationToken.None);
        var error = await Assert.That(async () => await file.CheckpointAsync(new CodecMoneyCodec())).Throws<InvalidDataException>();
        await Assert.That(error!.Message).Contains("app_money");
        await Assert.That((await File.ReadAllBytesAsync(file.Path, CancellationToken.None)).AsSpan().SequenceEqual(before)).IsTrue();
    }

    /// <summary>Rejects damaged envelopes and values of another type, with and without the codec.</summary>
    /// <param name="from">Stored text.</param>
    /// <param name="to">Damaged text.</param>
    /// <param name="registered">Whether the codec is registered.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("\"version\":1,", "\"version\":0,", true)]
    [Arguments("\"version\":1,", "\"version\":0,", false)]
    [Arguments("\"payload\":\"", "\"payload\":\"%", false)]
    [Arguments("extension\":\"app_money", "extension\":\"", false)]
    [Arguments("extension\":\"app_money", "extension\":\"app_other", true)]
    [Arguments("extension\":\"app_money", "extension\":\"app_other", false)]
    [Arguments("v app_money", "v VARCHAR", false)]
    [Arguments("v app_money", "v GEOMETRY", false)]
    [Arguments("v app_money", "v INTEGER", false)]
    public async Task DamagedStorageIsRejected(string from, string to, bool registered)
    {
        using var file = new CodecDatabase();
        await file.RunAsync(new CodecMoneyCodec(), Create, Insert);
        await file.CheckpointAsync(new CodecMoneyCodec());
        await file.RewriteAsync(json => json.Replace(from, to, StringComparison.Ordinal));
        ExtensionCodec[] codecs = registered ? [new CodecMoneyCodec()] : [];
        await Assert.That(async () => await file.CheckpointAsync(codecs)).Throws<InvalidDataException>();
    }

    /// <summary>Copies unavailable values through a backup.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BackupKeepsUnavailableValues()
    {
        using var file = new CodecDatabase();
        using var copy = new CodecDatabase();
        await file.RunAsync(new CodecMoneyCodec(), Create, Insert);
        await using (var database = await file.OpenAsync())
        {
            await database.CheckpointAsync(CancellationToken.None);
            await DatabaseBackup.WriteAsync(database.Current, copy.Path, new(), CancellationToken.None);
        }

        var checkedSnapshot = await DatabaseIntegrity.CheckAsync(copy.Path, new(), CancellationToken.None);
        await Assert.That(checkedSnapshot.Names).Contains("t");
        await Assert.That(await copy.EnvelopesAsync()).IsEquivalentTo(await file.EnvelopesAsync());
        await using var restored = await copy.OpenAsync(new CodecMoneyCodec());
        await Assert.That(await TextAsync(restored, Read)).IsEqualTo("1,EUR 5,10;2,USD -7,20;3,,30");
    }

    /// <summary>Joins rows and columns into one comparable text.</summary>
    /// <param name="database">Open database.</param>
    /// <param name="sql">Query.</param>
    /// <returns>Rows separated by semicolons.</returns>
    internal static async Task<string> TextAsync(DatabaseFile database, string sql)
    {
        var text = new System.Text.StringBuilder();
        await foreach (var row in database.Current.QuerySql(sql, CancellationToken.None))
        {
            _ = text.Append(text.Length == 0 ? string.Empty : ";").AppendJoin(',', row.Values);
        }

        return text.ToString();
    }

    /// <summary>Lists changes that do not read an amount.</summary>
    /// <returns>SQL statements.</returns>
    private static string[] Mutations() =>
    [
        "UPDATE t SET n = n + 1",
        "INSERT INTO t VALUES (1, NULL, 0) ON CONFLICT (id) DO UPDATE SET n = t.n + 1",
        "MERGE INTO t USING (SELECT 1 AS id UNION ALL SELECT 2 AS id) AS s ON t.id = s.id WHEN MATCHED THEN UPDATE SET n = t.n + 1",
        "UPDATE t SET n = (SELECT max(id) FROM t) + n - 2",
        "UPDATE t SET n = n + 1 WHERE id = 2",
        "DELETE FROM t WHERE id = 3",
        "INSERT INTO t (id, n) VALUES (4, 40)",
        "ALTER TABLE t ADD COLUMN note VARCHAR DEFAULT 'x'",
        "ALTER TABLE t RENAME COLUMN n TO total",
        "ALTER TABLE t ALTER COLUMN total TYPE BIGINT",
    ];
}
