// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises catalog ownership of attached view definitions.</summary>
public sealed class SqlAttachmentViewTests
{
    /// <summary>Checks nested borrowed views bind unqualified dependencies to their owning catalog.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task BorrowedNestedViewsResolveTheirOwnTables()
    {
        var primary = new Database();
        var attached = new Database();
        var token = CancellationToken.None;
        _ = await primary.ExecuteSqlAsync("CREATE TABLE items (id INT, label TEXT)", token);
        _ = await primary.ExecuteSqlAsync("INSERT INTO items VALUES (1, 'primary')", token);
        _ = await primary.ExecuteSqlAsync("CREATE VIEW selected AS SELECT id, label FROM items", token);
        _ = await attached.ExecuteSqlAsync("CREATE TABLE items (id INT, label TEXT)", token);
        _ = await attached.ExecuteSqlAsync("INSERT INTO items VALUES (1, 'attached')", token);
        _ = await attached.ExecuteSqlAsync("CREATE VIEW selected AS SELECT id, label FROM items", token);
        _ = await attached.ExecuteSqlAsync("CREATE VIEW nested AS SELECT id, label FROM selected", token);
        await using var connection = new DatabaseConnection(primary);
        await connection.AttachAsync("warehouse", attached, false, token);
        var rows = await connection.QuerySql("SELECT id, label FROM warehouse.nested", token).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["label"]).IsEqualTo("attached");
        var joined = await connection.QuerySql("SELECT p.label AS primary_label, v.label AS attached_label FROM items p JOIN warehouse.nested v ON p.id = v.id", token).ToArrayAsync();
        await Assert.That(joined.Length).IsEqualTo(1);
        await Assert.That(joined[0]["primary_label"]).IsEqualTo("primary");
        await Assert.That(joined[0]["attached_label"]).IsEqualTo("attached");
    }

    /// <summary>Checks view definitions cannot persist dependencies across catalogs.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CrossCatalogViewDependenciesAreRejected()
    {
        var primary = new Database();
        var attached = new Database();
        var token = CancellationToken.None;
        _ = await primary.ExecuteSqlAsync("CREATE TABLE items (id INT)", token);
        _ = await attached.ExecuteSqlAsync("CREATE TABLE items (id INT)", token);
        await using var connection = new DatabaseConnection(primary);
        await connection.AttachAsync("warehouse", attached, false, token);
        await Assert.That(async () => await connection.ExecuteSqlAsync("CREATE VIEW external_items AS SELECT id FROM warehouse.items", token)).Throws<InvalidOperationException>();
        await Assert.That(async () => await connection.ExecuteSqlAsync("CREATE VIEW warehouse.external_items AS SELECT p.id FROM main.items p", token)).Throws<InvalidOperationException>();
    }
}
