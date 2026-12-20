// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies escaped discovery scopes and namespace resolution.</summary>
public sealed class ScopedDiscoveryTests
{
    /// <summary>Default listings retain their established main-schema behavior.</summary>
    /// <param name="sql">Listing form.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SHOW")]
    [Arguments("SHOW TABLES")]
    [Arguments("SHOW TABLES FROM MAIN")]
    public async Task DefaultScope(string sql)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE stock (id INTEGER)", CancellationToken.None);
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(db.Current, sql)).IsEqualTo("stock");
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
        _ = await db.ExecuteSqlAsync("CREATE TABLE stock (id INTEGER)", token);

        // Seed catalog spellings independently of the DDL parser's identifier support.
        var tables = db.Current.Tables.SetItem(SqlSchemaNames.Key(schema, "item.with\"quote"), db.Current.Tables["stock"]);
        var definitions = SqlDefinitions.Empty with { Schemas = SqlDefinitions.Empty.Schemas.Add(schema) };
        var snapshot = new DatabaseSnapshot(0, tables) { Definitions = definitions };
        var rows = await snapshot.QuerySql($"SHOW TABLES FROM {scope};", token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0].Count).IsEqualTo(1);
        await Assert.That(rows[0]["name"]).IsEqualTo("item.with\"quote");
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
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(snapshot, "SHOW TABLES FROM \"temp\"")).IsEqualTo("scratch");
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
