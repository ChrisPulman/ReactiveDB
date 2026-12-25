// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Statements and their parts keep their meaning when they end with a line break.</summary>
public sealed class SqlLineBreakTests
{
    /// <summary>Column read by every query.</summary>
    private const string Value = "v";

    /// <summary>Objects used by the statements.</summary>
    private const string Setup = "CREATE SCHEMA reports; CREATE TABLE items (id INTEGER PRIMARY KEY, label VARCHAR); INSERT INTO items VALUES (1, 'red fox'), (2, 'whale'); "
        + "CREATE MACRO half(x) AS x / 2; PREPARE seven AS SELECT 7 AS v";

    /// <summary>Applies a statement that ends with a line break and reads its effect.</summary>
    /// <param name="sql">Statement.</param>
    /// <param name="query">Query for the effect.</param>
    /// <param name="expected">Invariant text of the result.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SET VARIABLE answer = 42\n", "SELECT getvariable('answer') AS v", "42")]
    [Arguments("SET VARIABLE answer = 'a\n'\r\n", "SELECT getvariable('answer') AS v", "a\n")]
    [Arguments("SET VARIABLE answer = (\nSELECT 42\n)\n", "SELECT getvariable('answer') AS v", "42")]
    [Arguments("SET bignum_max_digits = 42\n", "SELECT current_setting('bignum_max_digits') AS v", "42")]
    [Arguments("SET search_path = 'reports'\n", "SELECT current_schema() AS v", "reports")]
    [Arguments("USE reports\r\n", "SELECT current_schema() AS v", "reports")]
    [Arguments("CREATE SCHEMA sales\n", "SELECT count(*) AS v FROM information_schema.schemata WHERE schema_name = 'sales'", "1")]
    [Arguments("DROP SCHEMA reports\n", "SELECT count(*) AS v FROM information_schema.schemata WHERE schema_name = 'reports'", "0")]
    [Arguments("CREATE MACRO twice(x) AS x * 2\n", "SELECT twice(2) AS v", "4")]
    [Arguments("CREATE OR REPLACE MACRO half(x) AS x\n", "SELECT half(8) AS v", "8")]
    [Arguments("PREPARE six AS SELECT 6 AS v\n", "EXECUTE six", "6")]
    [Arguments("LOAD spatial\n", "SELECT ST_X(ST_Point(1, 2)) AS v", "1")]
    [Arguments("PRAGMA create_fts_index('items', 'id', 'label')\n", "SELECT id AS v FROM items WHERE fts_main_items.match_bm25(id, 'fox') IS NOT NULL", "1")]
    public async Task StatementsKeepTheirEffect(string sql, string query, string expected)
    {
        var database = await CreateAsync();
        _ = await database.ExecuteSqlAsync(sql, CancellationToken.None);
        await Assert.That(await ReadAsync(database.Current, query)).IsEqualTo(expected);
    }

    /// <summary>Reads a query that ends with a line break or contains a part that does.</summary>
    /// <param name="sql">Query.</param>
    /// <param name="expected">Invariant text of the result.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("EXECUTE seven\n", "7")]
    [Arguments("SELECT count(*) AS v FROM (\nSUMMARIZE items\n)", "2")]
    [Arguments("SELECT count(*) AS v FROM (\nSUMMARIZE SELECT id FROM items\n)", "1")]
    [Arguments("SELECT count(*) AS v FROM pragma_storage_info('items\n')", "2")]
    [Arguments("SELECT id AS v FROM items ORDER BY abs(\nid\n) DESC LIMIT 1", "2")]
    [Arguments("SELECT id AS v FROM items ORDER BY 0\n- id LIMIT 1", "2")]
    public async Task QueriesKeepTheirResult(string sql, string expected)
    {
        var database = await CreateAsync();
        await Assert.That(await ReadAsync(database.Current, sql)).IsEqualTo(expected);
    }

    /// <summary>Removes the named object.</summary>
    /// <param name="sql">Removal.</param>
    /// <param name="query">Query that needs the object.</param>
    /// <param name="error">Exception type of the query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("DEALLOCATE seven\n", "EXECUTE seven", typeof(InvalidOperationException))]
    [Arguments("DROP MACRO half\n", "SELECT half(8) AS v", typeof(FormatException))]
    public async Task RemovalsKeepTheirName(string sql, string query, Type error)
    {
        var database = await CreateAsync();
        _ = await database.ExecuteSqlAsync(sql, CancellationToken.None);
        var thrown = await Assert.That(async () => await ReadAsync(database.Current, query)).Throws<Exception>();
        await Assert.That(thrown!.GetType()).IsEqualTo(error);
    }

    /// <summary>Advances and reads the named sequence.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SequencesKeepTheirName()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE SEQUENCE numbers START WITH 5", CancellationToken.None);
        _ = await database.WriteAsync(
            static async (transaction, token) => _ = await transaction.QuerySql("SELECT nextval('numbers')\n", token).SingleAsync(token),
            CancellationToken.None);
        await Assert.That(await ReadAsync(database.Current, "SELECT currval('numbers') AS v\n")).IsEqualTo("5");
    }

    /// <summary>Runs every statement of a script with one statement on each line.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ScriptsKeepEveryStatement()
    {
        var database = new Database();
        _ = await database.ExecuteBatchAsync("CREATE SCHEMA sales\n;\nSET VARIABLE answer = 42\n;\r\nUSE sales\r\n;\n", CancellationToken.None);
        await Assert.That(await ReadAsync(database.Current, "SELECT getvariable('answer') AS v")).IsEqualTo("42");
        await Assert.That(await ReadAsync(database.Current, "SELECT current_schema() AS v")).IsEqualTo("sales");
    }

    /// <summary>Reads through the primary key when the definition of a view has its semicolon on a separate line.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ViewsUseTheKey()
    {
        var database = await CreateAsync();
        _ = await database.ExecuteSqlAsync("CREATE VIEW copies AS SELECT * FROM items\n;", CancellationToken.None);
        var plan = await database.Current.QuerySql("EXPLAIN SELECT label FROM copies WHERE id = 2", CancellationToken.None).ToArrayAsync();
        await Assert.That(Array.Exists(plan, static row => Equals(row["explain_key"], "scan") && Equals(row["explain_value"], "primary index"))).IsTrue();
    }

    /// <summary>Finds one row by its key without general planning.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PointQueriesUseTheKey()
    {
        var snapshot = (await CreateAsync()).Current;
        var row = await SqlPointProjection.Bind(snapshot, "SELECT label FROM items WHERE id = 2\n", CancellationToken.None)!.SingleAsync();
        await Assert.That(row["label"]).IsEqualTo("whale");
    }

    /// <summary>Finds one row of a named catalog by its key without general planning.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task QualifiedPointQueriesUseTheKey()
    {
        var snapshot = (await CreateAsync()).Current;
        var row = await SqlPointProjection.BindQualified(new([], snapshot), "SELECT label FROM reactivedb.main.items WHERE id = 2\n", CancellationToken.None)!.SingleAsync();
        await Assert.That(row["label"]).IsEqualTo("whale");
    }

    /// <summary>Selects the named catalog.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConnectionsSelectTheCatalog()
    {
        await using var connection = await ConnectAsync();
        _ = await connection.ExecuteSqlAsync("USE archive\n", CancellationToken.None);
        await Assert.That(Text(await connection.QuerySql("SELECT id AS v FROM items", CancellationToken.None).SingleAsync())).IsEqualTo("9");
    }

    /// <summary>Detaches the named catalog.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConnectionsDetachTheCatalog()
    {
        await using var connection = await ConnectAsync();
        _ = await connection.ExecuteSqlAsync("DETACH archive\n", CancellationToken.None);
        await Assert.That(async () => await connection.QuerySql("SELECT id FROM archive.items", CancellationToken.None).ToArrayAsync()).Throws<KeyNotFoundException>();
    }

    /// <summary>Writes the requested format when each option has its own line.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TransfersKeepTheirOptions()
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("CREATE TABLE items (id INTEGER, label VARCHAR)");
        _ = await root.ExecuteAsync("INSERT INTO items VALUES (1, 'a')");
        _ = await root.ExecuteAsync("COPY items TO 'items.txt' (\nFORMAT csv\n,\nHEADER false\n)\n");
        await Assert.That((await File.ReadAllTextAsync(root.Combine("items.txt"))).TrimEnd()).IsEqualTo("1,a");
    }

    /// <summary>Creates the objects used by the statements.</summary>
    /// <returns>Database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.ExecuteBatchAsync(Setup, CancellationToken.None);
        return database;
    }

    /// <summary>Attaches a second database with the same table name.</summary>
    /// <returns>Connection.</returns>
    private static async Task<DatabaseConnection> ConnectAsync()
    {
        var attached = new Database();
        _ = await attached.ExecuteBatchAsync("CREATE TABLE items (id INTEGER PRIMARY KEY); INSERT INTO items VALUES (9)", CancellationToken.None);
        var connection = new DatabaseConnection(await CreateAsync());
        await connection.AttachAsync("archive", attached, false, CancellationToken.None);
        return connection;
    }

    /// <summary>Reads the value of a single row.</summary>
    /// <param name="snapshot">Catalog.</param>
    /// <param name="sql">Query.</param>
    /// <returns>Invariant text.</returns>
    private static async Task<string?> ReadAsync(DatabaseSnapshot snapshot, string sql) =>
        Text(await snapshot.QuerySql(sql, CancellationToken.None).SingleAsync());

    /// <summary>Formats the value of one row.</summary>
    /// <param name="row">Row.</param>
    /// <returns>Invariant text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string? Text(IReadOnlyDictionary<string, object?> row) => Convert.ToString(row[Value], CultureInfo.InvariantCulture);
}
