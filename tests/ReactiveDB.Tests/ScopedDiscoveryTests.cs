// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies escaped discovery scopes and namespace resolution.</summary>
public sealed class ScopedDiscoveryTests
{
    /// <summary>Unqualified short table listing.</summary>
    private const string ShowTables = "SHOW TABLES";

    /// <summary>Expanded table listing.</summary>
    private const string ShowAllTables = "SHOW ALL TABLES";

    /// <summary>Table name column shared by the discovery statements.</summary>
    private const string Name = "name";

    /// <summary>Regular relation in the main schema.</summary>
    private const string Stock = "stock";

    /// <summary>Temporary relation in the live session.</summary>
    private const string Scratch = "scratch";

    /// <summary>Creates the regular relation without publishing additional data.</summary>
    private const string CreateStock = $"CREATE TABLE {Stock} (id INTEGER)";

    /// <summary>Expected short listing in name order.</summary>
    private static readonly object?[] LiveNames = [Scratch, Stock];

    /// <summary>Default listings retain their established main-schema behavior.</summary>
    /// <param name="sql">Listing form.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SHOW")]
    [Arguments(ShowTables)]
    [Arguments("SHOW TABLES FROM MAIN")]
    public async Task DefaultScope(string sql)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync(CreateStock, CancellationToken.None);
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(db.Current, sql)).IsEqualTo(Stock);
    }

    /// <summary>Lists tables created in an active transaction, including the temporary schema.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LiveTransactionListings()
    {
        var db = new Database();
        var token = CancellationToken.None;
        await using var connection = new DatabaseConnection(db);
        _ = await connection.ExecuteSqlAsync("BEGIN", token);
        _ = await connection.ExecuteSqlAsync(CreateStock, token);
        _ = await connection.ExecuteSqlAsync("CREATE TEMP TABLE scratch (id INTEGER)", token);

        var names = await connection.QuerySql(ShowTables, token).ToArrayAsync(token);
        await Assert.That(Array.ConvertAll(names, static row => row[Name])).IsEquivalentTo(LiveNames);
        var rows = await connection.QuerySql(ShowAllTables, token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(LiveNames.Length);
        foreach (var row in rows)
        {
            await Assert.That(row["temporary"]).IsEqualTo(Equals(row[Name], Scratch));
        }

        await Assert.That(Array.ConvertAll(rows, static row => row[Name])).IsEquivalentTo(LiveNames);
        var temporary = await connection.QuerySql("SHOW TABLES FROM temp", token).SingleAsync(token);
        await Assert.That(temporary[Name]).IsEqualTo(Scratch);
        await Assert.That(await db.Current.QuerySql(ShowAllTables, token).AnyAsync(token)).IsFalse();

        _ = await connection.ExecuteSqlAsync("ROLLBACK", token);
        await Assert.That(await connection.QuerySql(ShowTables, token).AnyAsync(token)).IsFalse();
    }

    /// <summary>Refreshes both listing forms for an existing role session and limits them to granted relations.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LiveRoleListings()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE ROLE reader", token);
        _ = await db.ExecuteSqlAsync("GRANT CONNECT ON DATABASE reactivedb TO reader", token);
        _ = await db.ExecuteSqlAsync("GRANT USAGE ON SCHEMA main TO reader", token);
        var session = db.OpenSqlSession("reader");
        await Assert.That(await session.QuerySql(ShowTables, token).AnyAsync(token)).IsFalse();

        _ = await db.ExecuteBatchAsync("CREATE TABLE stock (id INTEGER); CREATE TABLE hidden (id INTEGER); CREATE TEMP TABLE scratch (id INTEGER)", token);
        _ = await db.ExecuteSqlAsync("GRANT SELECT ON TABLE stock TO reader", token);
        foreach (var sql in new[] { ShowTables, ShowAllTables, "SHOW TABLES FROM main" })
        {
            var row = await session.QuerySql(sql, token).SingleAsync(token);
            await Assert.That(row[Name]).IsEqualTo(Stock);
        }

        await Assert.That(await session.QuerySql("SHOW TABLES FROM temp", token).AnyAsync(token)).IsFalse();
        await Assert.That(async () => await session.QuerySql("SHOW stock", token).AnyAsync(token)).Throws<UnauthorizedAccessException>();
    }

    /// <summary>Quoted components retain punctuation and compare without case sensitivity.</summary>
    /// <param name="schema">Stored schema name.</param>
    /// <param name="scope">Scope spelling.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("Reporting", "Reporting")]
    [Arguments("Reporting", "reporting")]
    [Arguments("Reporting", "reactivedb.Reporting")]
    [Arguments("Reporting", "\"ReactiveDB\" . \"REPORTING\"")]
    [Arguments("a.b", "\"a.b\"")]
    [Arguments("a.b", "\"reactivedb\".\"a.b\"")]
    [Arguments("a\"b", "\"a\"\"b\"")]
    [Arguments("a'b", "\"a'b\"")]
    [Arguments("reactivedb", "reactivedb.reactivedb")]
    public async Task EscapedScopes(string schema, string scope)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(CreateStock, token);

        // Seed catalog spellings independently of the DDL parser's identifier support.
        var tables = db.Current.Tables.SetItem(SqlSchemaNames.Key(schema, "item.with\"quote"), db.Current.Tables[Stock]);
        var definitions = SqlDefinitions.Empty with { Schemas = SqlDefinitions.Empty.Schemas.Add(schema) };
        var snapshot = new DatabaseSnapshot(0, tables) { Definitions = definitions };
        var rows = await snapshot.QuerySql($"SHOW TABLES FROM {scope};", token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0].Count).IsEqualTo(1);
        await Assert.That(rows[0][Name]).IsEqualTo("item.with\"quote");
    }

    /// <summary>Listings preserve snapshots, sort names and include views and temporary relations.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CatalogScopes()
    {
        var db = new Database();
        var token = CancellationToken.None;
        const string setup = "CREATE SCHEMA Reporting; CREATE TABLE Reporting.z (id INTEGER);"
            + " CREATE VIEW Reporting.a AS SELECT id FROM Reporting.z; CREATE TEMP TABLE scratch (id INTEGER)";
        _ = await db.ExecuteBatchAsync(setup, token);
        var snapshot = db.Current;
        _ = await db.ExecuteSqlAsync("CREATE TABLE Reporting.b (id INTEGER)", token);
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(snapshot, "SHOW TABLES FROM reactivedb.Reporting")).IsEqualTo("a,z");
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(db.Current, "SHOW TABLES FROM \"Reporting\"")).IsEqualTo("a,b,z");
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(snapshot, "SHOW TABLES FROM \"temp\"")).IsEqualTo(Scratch);
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(snapshot, "SHOW TABLES FROM \"reactivedb\".\"information_schema\"")).IsEqualTo(string.Empty);
        foreach (var scope in new[] { "\"main\"", "\"reactivedb\"", "\"reactivedb\" . \"main\"" })
        {
            await Assert.That(await SqlCatalogTestHelpers.ReadAsync(snapshot, $"SHOW TABLES FROM {scope}")).IsEqualTo(string.Empty);
        }
    }

    /// <summary>Malformed scopes never become relation descriptions.</summary>
    /// <param name="scope">Malformed scope.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("\"\"")]
    [Arguments("\"main")]
    [Arguments("reactivedb.main.extra")]
    [Arguments("reactivedb.")]
    [Arguments(".main")]
    [Arguments("main extra")]
    public async Task MalformedScopes(string scope) =>
        await Assert.That(() => new Database().Current.QuerySql($"SHOW TABLES FROM {scope}", CancellationToken.None)).Throws<FormatException>();

    /// <summary>Unknown scopes retain decoded diagnostics.</summary>
    /// <param name="scope">Unknown scope.</param>
    /// <param name="expected">Decoded identifier.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("\"other.db\".main", "other.db")]
    [Arguments("\"other\"\"db\".main", "other\"db")]
    [Arguments("\"missing.schema\"", "missing.schema")]
    [Arguments("\"missing\"\"schema\"", "missing\"schema")]
    [Arguments("reactivedb.missing", "missing")]
    public async Task UnknownScopes(string scope, string expected)
    {
        var error = await Assert.That(() => new Database().Current.QuerySql($"SHOW TABLES FROM {scope}", CancellationToken.None)).Throws<KeyNotFoundException>();
        await Assert.That(error!.Message).Contains(expected);
    }
}
