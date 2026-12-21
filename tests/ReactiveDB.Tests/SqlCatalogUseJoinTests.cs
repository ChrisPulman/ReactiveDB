// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks connection catalog selection across joins and scoped sources.</summary>
public sealed class SqlCatalogUseJoinTests
{
    /// <summary>Shared attached test text.</summary>
    private const string AttachedText = "attached";

    /// <summary>Shared primary test text.</summary>
    private const string PrimaryText = "primary";

    /// <summary>Explicit primary table label.</summary>
    private const string PrimaryLabel = "primary_label";

    /// <summary>Unqualified selected catalog label.</summary>
    private const string SelectedLabel = "selected_label";

    /// <summary>USE routes unqualified joins to the selected catalog while explicit catalogs remain independent.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task JoinsSelectedPrimaryAndOtherCatalogs()
    {
        await using var connection = await CreateConnectionAsync();
        const string sql = "SELECT a.label AS selected_label, p.label AS primary_label, w.label AS other_label "
            + "FROM items a JOIN reactivedb.main.items p ON a.id = p.id JOIN west.main.items w ON a.id = w.id";
        var row = await connection.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row[SelectedLabel]).IsEqualTo(AttachedText);
        await Assert.That(row[PrimaryLabel]).IsEqualTo(PrimaryText);
        await Assert.That(row["other_label"]).IsEqualTo("west");
    }

    /// <summary>CTE names take precedence and a local view resolves dependencies in its owning catalog.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CteAndSelectedViewResolveIndependently()
    {
        await using var connection = await CreateConnectionAsync();
        const string sql = "WITH items AS (SELECT 1 AS id, 'cte' AS label) "
            + "SELECT c.label AS cte_label, v.label AS selected_label, p.label AS primary_label "
            + "FROM items c JOIN selected v ON c.id = v.id JOIN reactivedb.main.items p ON c.id = p.id";
        var row = await connection.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["cte_label"]).IsEqualTo("cte");
        await Assert.That(row[SelectedLabel]).IsEqualTo(AttachedText);
        await Assert.That(row[PrimaryLabel]).IsEqualTo(PrimaryText);
    }

    /// <summary>User objects colliding with generated source identifiers remain independently addressable.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SyntheticSourceNameCollision()
    {
        await using var connection = await CreateConnectionAsync();
        const string sql = "SELECT a.label AS selected_label, p.label AS primary_label FROM __rx_catalog_0 a "
            + "JOIN reactivedb.main.__rx_catalog_0 p ON a.id = p.id";
        var row = await connection.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row[SelectedLabel]).IsEqualTo(AttachedText);
        await Assert.That(row[PrimaryLabel]).IsEqualTo(PrimaryText);
    }

    /// <summary>Creates three catalogs with overlapping names and selects the attached one.</summary>
    /// <returns>Open connection.</returns>
    private static async Task<DatabaseConnection> CreateConnectionAsync()
    {
        var primary = await CreateCatalogAsync(PrimaryText);
        var attached = await CreateCatalogAsync(AttachedText);
        var west = await CreateCatalogAsync("west");
        var connection = new DatabaseConnection(primary);
        await connection.AttachAsync("archive", attached, false, CancellationToken.None);
        await connection.AttachAsync("west", west, false, CancellationToken.None);
        _ = await connection.ExecuteSqlAsync("USE archive", CancellationToken.None);
        return connection;
    }

    /// <summary>Creates identically shaped local tables and views with a catalog-specific value.</summary>
    /// <param name="label">Catalog marker.</param>
    /// <returns>Populated catalog.</returns>
    private static async Task<Database> CreateCatalogAsync(string label)
    {
        var database = new Database();
        _ = await database.ExecuteBatchAsync(
            "CREATE TABLE items (id INTEGER, label VARCHAR); CREATE TABLE __rx_catalog_0 (id INTEGER, label VARCHAR); "
            + $"INSERT INTO items VALUES (1, '{label}'); INSERT INTO __rx_catalog_0 VALUES (1, '{label}'); "
            + "CREATE VIEW selected AS SELECT id, label FROM items",
            CancellationToken.None);
        return database;
    }
}
