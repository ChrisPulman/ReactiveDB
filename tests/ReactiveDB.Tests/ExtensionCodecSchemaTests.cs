// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks declarations, catalogs and constraints of application types with and without their codec.</summary>
public sealed class ExtensionCodecSchemaTests
{
    /// <summary>Stores one amount.</summary>
    private const string Insert = "INSERT INTO t VALUES (1, 'EUR 1')";

    /// <summary>Changes a row without assigning its amount.</summary>
    private const string Update = "UPDATE t SET id = 2";

    /// <summary>Counts the rows of the test table.</summary>
    private const string Count = "SELECT count(*) AS c FROM t";

    /// <summary>Shows declared types without the codec.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CatalogIsReadableWithoutCodec()
    {
        using var file = new CodecDatabase();
        await file.RunAsync(
            new CodecMoneyCodec(),
            "CREATE TABLE t (id INTEGER, v APP_Money, l app_money[], s STRUCT(a app_money, app_name VARCHAR), m MAP(VARCHAR, app_money))",
            "CREATE VIEW w AS SELECT v FROM t",
            "INSERT INTO t VALUES (1, 'EUR 1', NULL, NULL, NULL)");
        await using var database = await file.OpenAsync();
        const string sql = "SELECT data_type FROM information_schema.columns WHERE table_name = 't' ORDER BY ordinal_position";
        await Assert.That(await ExtensionCodecStorageTests.TextAsync(database, sql))
            .IsEqualTo("INTEGER;app_money;app_money[];STRUCT(a app_money, app_name VARCHAR);MAP(VARCHAR, app_money)");
        await Assert.That(await ExtensionCodecStorageTests.TextAsync(database, Count)).IsEqualTo("1");
        await Assert.That(async () => await ExtensionCodecStorageTests.TextAsync(database, "SELECT * FROM w")).Throws<ExtensionCodecUnavailableException>();
        _ = await database.ExecuteSqlAsync("ANALYZE t", CancellationToken.None);
        await Assert.That(await ExtensionCodecStorageTests.TextAsync(database, Count)).IsEqualTo("1");
    }

    /// <summary>Preserves nested values byte for byte without the codec.</summary>
    /// <param name="type">Column type.</param>
    /// <param name="value">SQL value.</param>
    /// <param name="read">Expression that reads the amount as text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("app_money[]", "['EUR 1', NULL]", "v[1]")]
    [Arguments("app_money[2]", "['EUR 1', 'EUR 1']", "v[2]")]
    [Arguments("STRUCT(a app_money, b INTEGER)", "{'a': 'EUR 1', 'b': 2}", "v.a")]
    [Arguments("MAP(VARCHAR, app_money)", "MAP {'k': 'EUR 1'}", "v['k']")]
    [Arguments("MAP(app_money, INTEGER)", "MAP {'EUR 1': 3}", "map_keys(v)[1]")]
    [Arguments("STRUCT(a app_money[])", "{'a': ['EUR 1']}", "v.a[1]")]
    [Arguments("TUPLE(INTEGER, app_money)", "ROW(1, 'EUR 1')", "v[2]")]
    [Arguments("UNION(a app_money, b INTEGER)", "union_value(a := CAST('EUR 1' AS app_money))", "union_extract(v, 'a')")]
    public async Task NestedValuesSurviveWithoutCodec(string type, string value, string read)
    {
        using var file = new CodecDatabase();
        await file.RunAsync(new CodecMoneyCodec(), $"CREATE TABLE t (id INTEGER PRIMARY KEY, v {type}, n INTEGER)", $"INSERT INTO t VALUES (1, {value}, 0)");
        await file.CheckpointAsync(new CodecMoneyCodec());
        var envelopes = await file.EnvelopesAsync();
        await Assert.That(envelopes).IsNotEmpty();
        await file.RunAsync(null, "UPDATE t SET n = 1");
        await file.CheckpointAsync();
        await Assert.That(await file.EnvelopesAsync()).IsEquivalentTo(envelopes);
        var sql = $"SELECT CAST({read} AS VARCHAR) AS v, n FROM t";
        await using (var database = await file.OpenAsync())
        {
            await Assert.That(async () => await ExtensionCodecStorageTests.TextAsync(database, sql)).Throws<ExtensionCodecUnavailableException>();
        }

        await using var restored = await file.OpenAsync(new CodecMoneyCodec());
        await Assert.That(await ExtensionCodecStorageTests.TextAsync(restored, sql)).IsEqualTo("EUR 1,1");
    }

    /// <summary>Expands a conditional struct without reading its unavailable value.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConditionalStructExpansionKeepsOtherColumns()
    {
        const string sql = "SELECT id, unnest(IF(id = 1, v, v)) FROM t";
        using var file = new CodecDatabase();
        await file.RunAsync(new CodecMoneyCodec(), "CREATE TABLE t (id INTEGER, v STRUCT(a app_money, b INTEGER))", "INSERT INTO t VALUES (1, {'a': 'EUR 1', 'b': 2})");
        await using (var database = await file.OpenAsync(new CodecMoneyCodec()))
        {
            await Assert.That(await ExtensionCodecStorageTests.TextAsync(database, sql)).IsEqualTo("1,EUR 1,2");
        }

        await using var reopened = await file.OpenAsync();
        var row = await reopened.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["id"]).IsEqualTo(1);
        await Assert.That(() => row["a"]).Throws<ExtensionCodecUnavailableException>();
        await Assert.That(() => row["b"]).Throws<ExtensionCodecUnavailableException>();
    }

    /// <summary>Keeps defaults, checks and generated columns that need a missing codec.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExpressionsWaitForTheirCodec()
    {
        const string create = """
            CREATE TABLE t (id INTEGER PRIMARY KEY, v app_money DEFAULT 'EUR 3', l app_money[] DEFAULT ['EUR 4'],
                n INTEGER, x VARCHAR GENERATED ALWAYS AS (CAST(v AS VARCHAR)), y GENERATED ALWAYS AS (upper(x)),
                z app_money GENERATED ALWAYS AS (app_money 'EUR 9'), CHECK (v <> CAST('EUR 0' AS app_money)))
            """;
        const string read = "SELECT id, CAST(v AS VARCHAR) AS v, CAST(l[1] AS VARCHAR) AS l, n, x, y, CAST(z AS VARCHAR) AS z FROM t ORDER BY id";
        using var file = new CodecDatabase();
        await file.RunAsync(new CodecMoneyCodec(), create, "INSERT INTO t (id, n) VALUES (1, 1)");
        await Assert.That(async () => await file.RunAsync(new CodecMoneyCodec(), "INSERT INTO t (id, v) VALUES (2, 'EUR 0')")).Throws<InvalidOperationException>();
        await using (var database = await file.OpenAsync())
        {
            await Assert.That(await ExtensionCodecStorageTests.TextAsync(database, "SELECT id, n FROM t")).IsEqualTo("1,1");
            foreach (var column in (string[])["v", "l", "x", "y", "z"])
            {
                await Assert.That(async () => await ExtensionCodecStorageTests.TextAsync(database, $"SELECT {column} FROM t")).Throws<ExtensionCodecUnavailableException>();
            }

            // The check must be evaluated before a changed row can be stored.
            await Assert.That(async () => await database.ExecuteSqlAsync("UPDATE t SET n = 2", CancellationToken.None)).Throws<ExtensionCodecUnavailableException>();
            await Assert.That(async () => await database.ExecuteSqlAsync("INSERT INTO t (id, n) VALUES (2, 2)", CancellationToken.None)).Throws<ExtensionCodecUnavailableException>();
            await database.CheckpointAsync(CancellationToken.None);
        }

        await file.RunAsync(new CodecMoneyCodec(), "INSERT INTO t (id, n) VALUES (2, 2)");
        await using var restored = await file.OpenAsync(new CodecMoneyCodec());
        await Assert.That(await ExtensionCodecStorageTests.TextAsync(restored, read)).IsEqualTo("1,EUR 3,EUR 4,1,EUR 3,EUR 3,EUR 9;2,EUR 3,EUR 4,2,EUR 3,EUR 3,EUR 9");
    }

    /// <summary>Requires the codec to prove that a changed row keeps a required generated value.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RequiredGeneratedValueNeedsCodecOnUpdate()
    {
        using var file = new CodecDatabase();
        await file.RunAsync(
            new CodecMoneyCodec(),
            "CREATE TABLE t (id INTEGER, v app_money, x VARCHAR GENERATED ALWAYS AS (CAST(v AS VARCHAR)) NOT NULL)",
            Insert);
        await Assert.That(async () => await file.RunAsync(null, Update)).Throws<ExtensionCodecUnavailableException>();
        await file.RunAsync(new CodecMoneyCodec(), Update);
        await Assert.That(async () => await file.RunAsync(new CodecMoneyCodec(), "INSERT INTO t VALUES (3, NULL)")).Throws<InvalidOperationException>();
    }

    /// <summary>Updates a table whose optional generated value cannot be computed.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OptionalGeneratedValueAllowsUpdate()
    {
        using var file = new CodecDatabase();
        await file.RunAsync(
            new CodecMoneyCodec(),
            "CREATE TABLE t (id INTEGER, v app_money, n BIGINT GENERATED ALWAYS AS (length(CAST(v AS VARCHAR))))",
            Insert);
        await file.RunAsync(null, Update);
        await using (var database = await file.OpenAsync())
        {
            await Assert.That(async () => await ExtensionCodecStorageTests.TextAsync(database, "SELECT sum(n) AS n FROM t")).Throws<ExtensionCodecUnavailableException>();
        }

        await using var restored = await file.OpenAsync(new CodecMoneyCodec());
        await Assert.That(await ExtensionCodecStorageTests.TextAsync(restored, "SELECT id, n FROM t")).IsEqualTo("2,5");
    }

    /// <summary>Rejects keys and indexes that would depend on the codec version.</summary>
    /// <param name="sql">Statement over an application type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CREATE TABLE k (v app_money PRIMARY KEY)")]
    [Arguments("CREATE TABLE k (v app_money UNIQUE)")]
    [Arguments("CREATE TABLE k (id INTEGER, v app_money, PRIMARY KEY (id, v))")]
    [Arguments("CREATE TABLE k (s STRUCT(a app_money) UNIQUE)")]
    [Arguments("CREATE TABLE k (v app_money, x VARCHAR GENERATED ALWAYS AS (CAST(v AS VARCHAR)) UNIQUE)")]
    [Arguments("CREATE TABLE k (id INTEGER, x VARCHAR GENERATED ALWAYS AS (CAST(TRY_CAST('EUR 1' AS app_money) AS VARCHAR)) UNIQUE)")]
    [Arguments("CREATE INDEX i ON t (v)")]
    [Arguments("CREATE UNIQUE INDEX i ON t (v)")]
    [Arguments("CREATE INDEX i ON t (id) WHERE v IS NOT NULL")]
    [Arguments("CREATE TABLE k (v app_unknown)")]
    [Arguments("SELECT CAST('x' AS app_unknown)")]
    public async Task UnsupportedDeclarationsAreRejected(string sql)
    {
        using var file = new CodecDatabase();
        await using var database = await file.OpenAsync(new CodecMoneyCodec());
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, v app_money)", CancellationToken.None);
        await Assert.That(async () => await database.ExecuteSqlAsync(sql, CancellationToken.None)).Throws<FormatException>();
    }

    /// <summary>Finds the codec requirement inside named types.</summary>
    /// <param name="type">Column type that uses the named types.</param>
    /// <param name="value">SQL value.</param>
    /// <param name="read">Expression that reads the amount.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("price", "'EUR 1'", "v")]
    [Arguments("line", "{'a': 'EUR 1', 'b': 2}", "v.a")]
    [Arguments("prices", "['EUR 1', NULL]", "v[1]")]
    [Arguments("STRUCT(x line)", "{'x': {'a': 'EUR 1', 'b': 2}}", "v.x.a")]
    [Arguments("price[]", "['EUR 1']", "v[1]")]
    public async Task NamedTypesNeedTheirCodec(string type, string value, string read)
    {
        string[] types = ["CREATE TYPE price AS app_money", "CREATE TYPE line AS STRUCT(a price, b INTEGER)", "CREATE TYPE prices AS app_money[]"];
        var sql = $"SELECT CAST({read} AS VARCHAR) AS v FROM t";
        using var file = new CodecDatabase();
        await file.RunAsync(new CodecMoneyCodec(), [.. types, $"CREATE TABLE t (id INTEGER, v {type})", $"INSERT INTO t VALUES (1, {value})"]);
        await using (var database = await file.OpenAsync())
        {
            await Assert.That(await ExtensionCodecStorageTests.TextAsync(database, "SELECT id FROM t")).IsEqualTo("1");
            await Assert.That(async () => await ExtensionCodecStorageTests.TextAsync(database, "SELECT v FROM t")).Throws<ExtensionCodecUnavailableException>();
            await Assert.That(async () => await ExtensionCodecStorageTests.TextAsync(database, sql)).Throws<ExtensionCodecUnavailableException>();
            await database.CheckpointAsync(CancellationToken.None);
        }

        await using var restored = await file.OpenAsync(new CodecMoneyCodec());
        await Assert.That(await ExtensionCodecStorageTests.TextAsync(restored, sql)).IsEqualTo("EUR 1");
        await Assert.That(async () => await restored.ExecuteSqlAsync("CREATE INDEX i ON t (v)", CancellationToken.None)).Throws<FormatException>();
        await Assert.That(async () => await restored.ExecuteSqlAsync($"CREATE TABLE k (v {type} UNIQUE)", CancellationToken.None)).Throws<FormatException>();
    }

    /// <summary>Changes columns with the codec, and rejects reading the old value without it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AlterColumnReadsTheOldValue()
    {
        const string alter = "ALTER TABLE t ALTER COLUMN v TYPE VARCHAR";
        using var file = new CodecDatabase();
        await file.RunAsync(new CodecMoneyCodec(), "CREATE TABLE t (id INTEGER, v app_money)", Insert);
        await Assert.That(async () => await file.RunAsync(null, alter)).Throws<ExtensionCodecUnavailableException>();
        await Assert.That(async () => await file.RunAsync(null, "INSERT INTO t VALUES (2, 'EUR 2')")).Throws<ExtensionCodecUnavailableException>();
        await file.RunAsync(new CodecMoneyCodec(), alter);
        await using var database = await file.OpenAsync();
        await Assert.That(await ExtensionCodecStorageTests.TextAsync(database, "SELECT v FROM t")).IsEqualTo("EUR 1");
    }

    /// <summary>Drops or replaces a column whose values cannot be read.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnavailableColumnCanBeReplaced()
    {
        using var file = new CodecDatabase();
        await file.RunAsync(new CodecMoneyCodec(), "CREATE TABLE t (id INTEGER, v app_money, u app_money)", "INSERT INTO t VALUES (1, 'EUR 1', 'EUR 2')");
        await file.RunAsync(null, "ALTER TABLE t ALTER COLUMN v TYPE INTEGER USING id + 1", "ALTER TABLE t DROP COLUMN u", "UPDATE t SET v = v + 1");
        await using var database = await file.OpenAsync();
        await Assert.That(await ExtensionCodecStorageTests.TextAsync(database, "SELECT * FROM t")).IsEqualTo("1,3");
    }
}
