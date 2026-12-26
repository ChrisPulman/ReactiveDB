// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks SQL operations on application values.</summary>
public sealed class ExtensionCodecSqlTests
{
    /// <summary>Newer payload version.</summary>
    private const int Newer = 2;

    /// <summary>Sample amount.</summary>
    private const int Amount = 5;

    /// <summary>Second application type.</summary>
    private const string Other = "app_other";

    /// <summary>Creates the test table.</summary>
    private const string Create = "CREATE TABLE t (id INTEGER, v app_money)";

    /// <summary>Adds three amounts, two of them equal.</summary>
    private const string Insert = "INSERT INTO t VALUES (1, 'EUR 5'), (2, 'EUR 1'), (3, 'EUR 5'), (4, NULL)";

    /// <summary>Evaluates expressions over application values.</summary>
    /// <param name="sql">Query.</param>
    /// <param name="expected">Expected rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT id FROM t WHERE v IS NOT NULL ORDER BY v, id", "2;1;3")]
    [Arguments("SELECT CAST(v AS VARCHAR) AS v, count(*) AS c FROM t WHERE v IS NOT NULL GROUP BY v ORDER BY v", "EUR 1,1;EUR 5,2")]
    [Arguments("SELECT count(DISTINCT v) AS c FROM t", "2")]
    [Arguments("SELECT CAST(max(v) AS VARCHAR) AS v FROM t", "EUR 5")]
    [Arguments("SELECT a.id, b.id AS other FROM t a JOIN t b ON a.v = b.v WHERE a.id < b.id", "1,3")]
    [Arguments("SELECT id FROM t WHERE v = app_money 'EUR 1'", "2")]
    [Arguments("SELECT id FROM t WHERE v < 'EUR 5'::app_money", "2")]
    [Arguments("SELECT TRY_CAST('bad' AS app_money) AS v", "")]
    [Arguments("SELECT CAST(TRY_CAST('EUR 2' AS app_money) AS VARCHAR) AS v", "EUR 2")]
    [Arguments("SELECT typeof(v) AS v FROM t WHERE id = 1", "app_money")]
    [Arguments("SELECT CAST(CAST(['EUR 2'] AS app_money[])[1] AS VARCHAR) AS v", "EUR 2")]
    [Arguments("SELECT CAST('app_money' AS TYPE) AS v", "app_money")]
    public async Task QueriesUseApplicationValues(string sql, string expected)
    {
        using var file = new CodecDatabase();
        await using var database = await file.OpenAsync(new CodecMoneyCodec());
        _ = await database.ExecuteSqlAsync(Create, CancellationToken.None);
        _ = await database.ExecuteSqlAsync(Insert, CancellationToken.None);
        await Assert.That(await ExtensionCodecStorageTests.TextAsync(database, sql)).IsEqualTo(expected);
    }

    /// <summary>Rejects conversions and comparisons that need an explicit cast.</summary>
    /// <param name="sql">Query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT CAST('bad' AS app_money) AS v")]
    [Arguments("SELECT app_money 'bad' AS v")]
    [Arguments("SELECT CAST(5 AS app_money) AS v")]
    [Arguments("SELECT CAST(v AS INTEGER) AS v FROM t")]
    [Arguments("SELECT CAST(v AS VARIANT) AS v FROM t")]
    public async Task InvalidConversionsAreRejected(string sql)
    {
        using var file = new CodecDatabase();
        await using var database = await file.OpenAsync(new CodecMoneyCodec());
        _ = await database.ExecuteSqlAsync(Create, CancellationToken.None);
        _ = await database.ExecuteSqlAsync(Insert, CancellationToken.None);
        await Assert.That(async () => await ExtensionCodecStorageTests.TextAsync(database, sql)).Throws<FormatException>();
    }

    /// <summary>Uses the codec order and falls back to the encoded bytes for ties.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CodecDefinesOrder()
    {
        using var file = new CodecDatabase();
        await using var database = await file.OpenAsync(new CodecMoneyCodec(descending: true));
        _ = await database.ExecuteSqlAsync(Create, CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO t VALUES (1, 'USD 5'), (2, 'EUR 9'), (3, 'EUR 5')", CancellationToken.None);
        await Assert.That(await ExtensionCodecStorageTests.TextAsync(database, "SELECT id FROM t ORDER BY v")).IsEqualTo("2;3;1");
    }

    /// <summary>Binds values created by the application, including values from another codec instance.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ParametersAcceptApplicationValues()
    {
        using var file = new CodecDatabase();
        await using var database = await file.OpenAsync(new CodecMoneyCodec(Newer));
        _ = await database.ExecuteSqlAsync(Create, CancellationToken.None);
        var insert = SqlParameters.Prepare("INSERT INTO t VALUES (?, ?)");
        var foreign = new CodecMoneyCodec().CreateValue(new(Amount, "EUR"));
        _ = await insert.Bind(1, foreign).ExecuteAsync(database);
        await Assert.That(async () => await insert.Bind(Newer, new CodecNullCodec().CreateValue("x")).ExecuteAsync(database)).Throws<FormatException>();
        await Assert.That(async () => await insert.Bind(Newer, new CodecMoneyCodec(1, Other).CreateValue(new(1, "EUR"))).ExecuteAsync(database)).Throws<FormatException>();
        var rows = await SqlParameters.Prepare("SELECT v FROM t WHERE v = ?").Bind(new CodecMoneyCodec(Newer).CreateValue(new(Amount, "EUR"))).Query(database.Current).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(((ExtensionValue)rows[0]["v"]!).Version).IsEqualTo(Newer);
    }

    /// <summary>Uses application types in scripts, batches and prepared statements.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ScriptsAndPreparedStatementsResolveTypes()
    {
        using var file = new CodecDatabase();
        await using var database = await file.OpenAsync(new CodecMoneyCodec());
        _ = await database.ExecuteBatchAsync($"{Create}; {Insert}", CancellationToken.None);
        await using var connection = new DatabaseConnection(database);
        var results = await connection.ExecuteScriptAsync("INSERT INTO t VALUES (5, app_money 'EUR 7'); SELECT CAST(v AS VARCHAR) AS v FROM t WHERE id = 5", CancellationToken.None);
        await Assert.That(results.Count).IsEqualTo(1);
        await Assert.That(database.Current.TryApplySession("PREPARE p (INTEGER, app_money) AS SELECT CAST($2 AS VARCHAR) AS v FROM t WHERE id = $1")).IsTrue();
        await Assert.That(await ExtensionCodecStorageTests.TextAsync(database, "EXECUTE p(5, 'EUR 8')")).IsEqualTo("EUR 8");
        await Assert.That(() => database.Current.TryApplySession("PREPARE q (app_unknown) AS SELECT $1")).Throws<FormatException>();
        await Assert.That(async () => await database.ExecuteBatchAsync("INSERT INTO t VALUES (6, app_unknown 'x')", CancellationToken.None)).Throws<FormatException>();
        _ = database.Current.TryApplySession("SET buffer_max_rows = 100");
        _ = database.Current.TryApplySession("RESET buffer_max_rows");
        await Assert.That(await ExtensionCodecStorageTests.TextAsync(database, "SELECT id FROM t WHERE v = app_money 'EUR 7'")).IsEqualTo("5");
    }

    /// <summary>Infers the type of a created table and rejects a mixture of application types.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CreatedTablesInferApplicationTypes()
    {
        using var file = new CodecDatabase();
        await using var database = await file.OpenAsync(new CodecMoneyCodec(), new CodecMoneyCodec(1, Other));
        _ = await database.ExecuteSqlAsync(Create, CancellationToken.None);
        _ = await database.ExecuteSqlAsync(Insert, CancellationToken.None);
        _ = await database.ExecuteSqlAsync("CREATE TABLE c AS SELECT coalesce(v, v) AS v, [v] AS l FROM t", CancellationToken.None);
        await Assert.That(await ExtensionCodecStorageTests.TextAsync(database, "SELECT CAST(max(v) AS VARCHAR) AS v FROM c")).IsEqualTo("EUR 5");
        SqlInferredType inferred = default;
        inferred.Observe(new CodecMoneyCodec().CreateValue(new(1, "EUR")), 0);
        await Assert.That(inferred.Declaration()).IsEqualTo("app_money");
        await Assert.That(static () =>
        {
            SqlInferredType mixed = default;
            mixed.Observe(new CodecMoneyCodec().CreateValue(new(1, "EUR")), 0);
            mixed.Observe(new CodecMoneyCodec(1, Other).CreateValue(new(1, "EUR")), 0);
        }).Throws<FormatException>();
        await Assert.That(SqlInferredType.IsScalar(new CodecMoneyCodec().CreateValue(new(1, "EUR")))).IsTrue();
    }

    /// <summary>Skips generated text columns that depend on a codec in a full-text index.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FullTextIndexRejectsCodecColumns()
    {
        var table = new SqlColumn("x VARCHAR", [], []);
        await Assert.That(SqlFtsDefinition.IsText(table)).IsTrue();
        table.DependOnCodec();
        await Assert.That(SqlFtsDefinition.IsText(table)).IsFalse();
    }

    /// <summary>Exports values as text and imports them again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CsvUsesTheTextForm()
    {
        using var file = new CodecDatabase();
        await using var database = await file.OpenAsync(new CodecMoneyCodec());
        database.FileTransferRoot = Path.GetDirectoryName(file.Path);
        _ = await database.ExecuteSqlAsync(Create, CancellationToken.None);
        _ = await database.ExecuteSqlAsync(Insert, CancellationToken.None);
        _ = await database.ExecuteSqlAsync("COPY t TO 'amounts.csv' (HEADER)", CancellationToken.None);
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(database.FileTransferRoot!, "amounts.csv"))).Contains("2,EUR 1");
        _ = await database.ExecuteSqlAsync("CREATE TABLE copy (id INTEGER, v app_money)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("COPY copy FROM 'amounts.csv' (HEADER)", CancellationToken.None);
        await Assert.That(await ExtensionCodecStorageTests.TextAsync(database, "SELECT count(*) AS c FROM t JOIN copy c ON c.id = t.id AND c.v = t.v")).IsEqualTo("3");
    }

    /// <summary>Opens attached files without codecs, even when the primary database has them.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AttachedFilesHaveNoCodecs()
    {
        using var file = new CodecDatabase();
        await file.RunAsync(new CodecMoneyCodec(), Create, Insert);
        await using var primary = await DatabaseFile.OpenAsync(
            Path.Combine(Path.GetDirectoryName(file.Path)!, "primary.dbrx"),
            new DatabaseSchema().RegisterCodec(new CodecMoneyCodec()),
            CancellationToken.None);
        await using var connection = new DatabaseConnection(primary, Path.GetDirectoryName(file.Path));
        _ = await connection.ExecuteSqlAsync("ATTACH 'codec.dbrx' AS other", CancellationToken.None);
        var row = await connection.QuerySql("SELECT id, v FROM other.t WHERE id = 1", CancellationToken.None).SingleAsync();
        await Assert.That(row["id"]).IsEqualTo(1);
        await Assert.That(() => row["v"]).Throws<ExtensionCodecUnavailableException>();
    }

    /// <summary>Reports that spill files cannot hold application values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SpillingApplicationValuesIsRejected()
    {
        using var file = new CodecDatabase();
        await using var database = await file.OpenAsync(new CodecMoneyCodec());
        _ = await database.ExecuteSqlAsync(Create, CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO t SELECT i, 'EUR ' || CAST(i AS VARCHAR) FROM range(20000) r(i)", CancellationToken.None);
        _ = database.Current.TryApplySession("SET query_memory_bytes = 65536");
        var error = await Assert.That(async () => await ExtensionCodecStorageTests.TextAsync(database, "SELECT id, v FROM t ORDER BY v")).Throws<Exception>();
        await Assert.That(error!.Message).Contains("ExtensionValue");
    }
}
