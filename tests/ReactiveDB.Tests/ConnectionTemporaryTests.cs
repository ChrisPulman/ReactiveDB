// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Verifies temporary catalogs belong to the connection that created them.</summary>
public sealed class ConnectionTemporaryTests
{
    /// <summary>Borrowed database alias.</summary>
    private const string Archive = "archive";

    /// <summary>Listing scoped to the temporary namespace.</summary>
    private const string ShowTemporary = "SHOW TABLES FROM temp";

    /// <summary>Reads a temporary view that resolves a shadowed table and macro.</summary>
    private const string ViewQuery = "SELECT value FROM visible";

    /// <summary>The table query shared by the transaction and prepared statement checks.</summary>
    private const string TableQuery = "SELECT value FROM items";

    /// <summary>Invokes the visible macro on the visible table.</summary>
    private const string AdjustQuery = "SELECT adjust(value) AS value FROM items";

    /// <summary>Lists visible tables.</summary>
    private const string ShowTables = "SHOW TABLES";

    /// <summary>Executes the prepared relation query.</summary>
    private const string ExecuteReadItems = "EXECUTE read_items";

    /// <summary>Quoted writes in a selected schema use the visible temporary relation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task QuotedTemporaryShadow()
    {
        await using var connection = new DatabaseConnection(new Database());
        _ = await connection.ExecuteScriptAsync(
            """CREATE SCHEMA chosen; USE chosen; CREATE TEMP TABLE "scratch item" (value INTEGER); INSERT INTO "scratch item" VALUES (7)""",
            default);
        await Assert.That(await ReadAsync(connection, "SELECT value FROM \"scratch item\"")).IsEqualTo("7");
    }

    /// <summary>Storage extensions remain accessible and a read-only attachment refuses prepared mutations.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SessionRoutingKeepsHostGrants()
    {
        var database = new Database();
        await using var connection = new DatabaseConnection(database);
        _ = await connection.ExecuteSqlAsync("LOAD spatial", default);
        await Assert.That(await connection.QuerySql("SELECT ST_X(ST_Point(1,2))", default).CountAsync()).IsEqualTo(1);
        await connection.AttachAsync(Archive, new Database(), true, default);
        _ = await connection.ExecuteSqlAsync("USE archive", default);
        await Assert.That(async () => await connection.ExecuteSqlAsync("PREPARE change_row AS DELETE FROM t", default)).Throws<InvalidOperationException>();
    }

    /// <summary>Each connection and the database's implicit session can shadow the same persistent objects independently.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TemporaryObjectsAreIsolatedAndClosingOneSessionPreservesOthers()
    {
        var token = CancellationToken.None;
        var database = new Database();
        _ = await database.ExecuteBatchAsync("CREATE TABLE items (value INTEGER); INSERT INTO items VALUES (1); CREATE MACRO adjust(x) AS x + 100", token);
        _ = await database.ExecuteBatchAsync(
            "CREATE TEMP TABLE items (value INTEGER); INSERT INTO items VALUES (2); "
            + "CREATE TEMP MACRO adjust(x) AS x + 200; CREATE TEMP VIEW visible AS SELECT adjust(value) AS value FROM items", token);
        await using var first = new DatabaseConnection(database);
        await using var second = new DatabaseConnection(database);
        _ = await first.ExecuteScriptAsync(
            "CREATE TEMP TABLE items (value INTEGER); INSERT INTO items VALUES (3); "
            + "CREATE TEMP MACRO adjust(x) AS x + 300; CREATE TEMP VIEW visible AS SELECT adjust(value) AS value FROM items", token);
        _ = await second.ExecuteScriptAsync(
            "CREATE TEMP TABLE items (value INTEGER); INSERT INTO items VALUES (4); "
            + "CREATE TEMP MACRO adjust(x) AS x + 400; CREATE TEMP VIEW visible AS SELECT adjust(value) AS value FROM items", token);

        await Assert.That(await ReadAsync(first, ViewQuery)).IsEqualTo("303");
        await Assert.That(await ReadAsync(second, ViewQuery)).IsEqualTo("404");
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(database.Current, ViewQuery)).IsEqualTo("202");
        await using (var fresh = new DatabaseConnection(database))
        {
            await Assert.That(await ReadAsync(fresh, AdjustQuery)).IsEqualTo("101");
            await Assert.That(async () => await ReadAsync(fresh, ViewQuery)).Throws<KeyNotFoundException>();
        }

        await first.DisposeAsync();
        await Assert.That(await ReadAsync(second, ViewQuery)).IsEqualTo("404");
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(database.Current, ViewQuery)).IsEqualTo("202");
    }

    /// <summary>Discovery exposes each session's temporary relations without leaking a sibling session's names.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DiscoveryIsScopedToTheConnection()
    {
        var token = CancellationToken.None;
        var database = new Database();
        _ = await database.ExecuteBatchAsync("CREATE TABLE shared (value INTEGER); CREATE TEMP TABLE implicit_only (value INTEGER)", token);
        await using var first = new DatabaseConnection(database);
        await using var second = new DatabaseConnection(database);
        _ = await first.ExecuteScriptAsync("CREATE TEMP TABLE first_only (value INTEGER); CREATE TEMP VIEW first_view AS SELECT value FROM first_only", token);
        _ = await second.ExecuteSqlAsync("CREATE TEMP TABLE second_only (value INTEGER)", token);

        foreach (var sql in new[] { ShowTables, "SHOW ALL TABLES", "SELECT table_name AS name FROM information_schema.tables ORDER BY table_name" })
        {
            await Assert.That(await NamesAsync(first, sql)).IsEqualTo("first_only,first_view,shared");
            await Assert.That(await NamesAsync(second, sql)).IsEqualTo("second_only,shared");
        }

        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(database.Current, ShowTables)).IsEqualTo("implicit_only,shared");
    }

    /// <summary>Rollback and savepoints restore only the executing session's temporary objects.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RollbackAndSavepointRestoreSessionState()
    {
        var token = CancellationToken.None;
        var database = new Database();
        await using var first = new DatabaseConnection(database);
        await using var second = new DatabaseConnection(database);
        _ = await first.ExecuteScriptAsync("CREATE TEMP TABLE items (value INTEGER); INSERT INTO items VALUES (1); CREATE TEMP MACRO adjust(x) AS x + 10", token);
        _ = await second.ExecuteScriptAsync("CREATE TEMP TABLE items (value INTEGER); INSERT INTO items VALUES (9); CREATE TEMP MACRO adjust(x) AS x + 90", token);
        _ = await first.ExecuteScriptAsync(
            "BEGIN; SAVEPOINT original; INSERT INTO items VALUES (2); DROP MACRO adjust; "
            + "CREATE TEMP MACRO adjust(x) AS x + 20; ROLLBACK TO original; RELEASE original; COMMIT", token);
        await Assert.That(await ReadAsync(first, AdjustQuery)).IsEqualTo("11");
        await Assert.That(await ReadAsync(second, AdjustQuery)).IsEqualTo("99");
        _ = await first.ExecuteScriptAsync("BEGIN; DROP TABLE items; DROP MACRO adjust; ROLLBACK", token);
        await Assert.That(await ReadAsync(first, AdjustQuery)).IsEqualTo("11");
        await Assert.That(await ReadAsync(second, AdjustQuery)).IsEqualTo("99");
    }

    /// <summary>Prepared statements resolve temporary objects in the owning connection at execution time.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreparedStatementsUseCurrentTemporaryCatalog()
    {
        var token = CancellationToken.None;
        var database = new Database();
        _ = await database.ExecuteBatchAsync("CREATE TABLE items (value INTEGER); INSERT INTO items VALUES (1)", token);
        await using var first = new DatabaseConnection(database);
        await using var second = new DatabaseConnection(database);
        _ = await first.ExecuteSqlAsync("PREPARE read_items AS SELECT value FROM items", token);
        _ = await second.ExecuteSqlAsync("PREPARE read_items AS SELECT value FROM items", token);
        _ = await first.ExecuteScriptAsync("CREATE TEMP TABLE items (value INTEGER); INSERT INTO items VALUES (2)", token);
        _ = await second.ExecuteScriptAsync("CREATE TEMP TABLE items (value INTEGER); INSERT INTO items VALUES (3)", token);
        await Assert.That(await ReadAsync(first, ExecuteReadItems)).IsEqualTo("2");
        await Assert.That(await ReadAsync(second, ExecuteReadItems)).IsEqualTo("3");
        _ = await first.ExecuteSqlAsync("DROP TABLE items", token);
        await Assert.That(await ReadAsync(first, ExecuteReadItems)).IsEqualTo("1");
        await Assert.That(await ReadAsync(second, ExecuteReadItems)).IsEqualTo("3");
    }

    /// <summary>Two attachments to the same handle have independent temporary catalogs and preserve the implicit session.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AttachedHandlesHaveIndependentTemporaryCatalogs()
    {
        var token = CancellationToken.None;
        var attached = new Database();
        _ = await attached.ExecuteBatchAsync("CREATE TABLE items (value INTEGER); INSERT INTO items VALUES (1); CREATE TEMP TABLE implicit_only (value INTEGER)", token);
        await using var first = new DatabaseConnection(new Database());
        await using var second = new DatabaseConnection(new Database());
        await first.AttachAsync(Archive, attached, false, token);
        await second.AttachAsync(Archive, attached, false, token);
        _ = await first.ExecuteScriptAsync("USE archive; CREATE TEMP TABLE items (value INTEGER); INSERT INTO items VALUES (2); CREATE TEMP VIEW first_view AS SELECT value FROM items", token);
        _ = await second.ExecuteScriptAsync("USE archive; CREATE TEMP TABLE items (value INTEGER); INSERT INTO items VALUES (3); CREATE TEMP VIEW second_view AS SELECT value FROM items", token);
        await Assert.That(await ReadAsync(first, TableQuery)).IsEqualTo("2");
        await Assert.That(await ReadAsync(second, TableQuery)).IsEqualTo("3");
        await Assert.That(await NamesAsync(first, ShowTemporary)).IsEqualTo("first_view,items");
        await Assert.That(await NamesAsync(second, ShowTemporary)).IsEqualTo("items,second_view");
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(attached.Current, TableQuery)).IsEqualTo("1");
        await first.DisposeAsync();
        await Assert.That(await ReadAsync(second, TableQuery)).IsEqualTo("3");
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(attached.Current, ShowTables)).IsEqualTo("implicit_only,items");
    }

    /// <summary>A selected non-default schema retains temporary shadowing for DDL, writes and prepared queries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SelectedCatalogUsesTemporaryObjectsAndPreparedQueries()
    {
        var token = CancellationToken.None;
        var attached = new Database();
        _ = await attached.ExecuteBatchAsync(
            "CREATE SCHEMA reporting; CREATE TABLE reporting.items (value INTEGER); INSERT INTO reporting.items VALUES (7)",
            token);
        await using var connection = new DatabaseConnection(new Database());
        await connection.AttachAsync(Archive, attached, false, token);
        _ = await connection.ExecuteScriptAsync("USE archive.reporting; CREATE TEMP TABLE items AS SELECT * FROM items", token);
        _ = await connection.ExecuteScriptAsync("INSERT INTO items VALUES (8); CREATE TEMP VIEW visible AS SELECT value FROM items", token);
        await Assert.That(await NamesAsync(connection, ShowTemporary)).IsEqualTo("items,visible");
        await Assert.That(await ReadAsync(connection, "SELECT count(*) AS value FROM visible")).IsEqualTo("2");
        _ = await connection.ExecuteSqlAsync("PREPARE selected(INTEGER) AS SELECT value FROM items WHERE value = $1", token);
        await Assert.That(await ReadAsync(connection, "EXECUTE selected(8)")).IsEqualTo("8");
        var result = await connection.ExecuteScriptAsync("EXECUTE selected(7)", token);
        await Assert.That(Convert.ToString(result[0].Rows[0]["value"], CultureInfo.InvariantCulture)).IsEqualTo("7");
        _ = await connection.ExecuteScriptAsync("DROP VIEW visible; DROP TABLE items", token);
        await Assert.That(await ReadAsync(connection, TableQuery)).IsEqualTo("7");
        await Assert.That(await ReadAsync(connection, "EXECUTE selected(7)")).IsEqualTo("7");
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(attached.Current, "SELECT value FROM reporting.items")).IsEqualTo("7");
    }

    /// <summary>Reads the single value projected by a query.</summary>
    /// <param name="connection">The session to query.</param>
    /// <param name="sql">The query text.</param>
    /// <returns>The invariant scalar representation.</returns>
    private static async Task<string?> ReadAsync(DatabaseConnection connection, string sql) =>
        Convert.ToString((await connection.QuerySql(sql, CancellationToken.None).SingleAsync())["value"], CultureInfo.InvariantCulture);

    /// <summary>Reads discovery names in ordinal order.</summary>
    /// <param name="connection">The session to query.</param>
    /// <param name="sql">The discovery query.</param>
    /// <returns>Comma-separated relation names.</returns>
    private static async Task<string> NamesAsync(DatabaseConnection connection, string sql)
    {
        var rows = await connection.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        var names = new List<string>(rows.Length);
        foreach (var row in rows)
        {
            names.Add((string)row["name"]!);
        }

        names.Sort(StringComparer.Ordinal);
        return string.Join(',', names);
    }
}
