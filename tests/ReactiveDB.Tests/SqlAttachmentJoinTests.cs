// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies joins across connection catalog boundaries.</summary>
public sealed class SqlAttachmentJoinTests
{
    /// <summary>Primary label used by the fixture.</summary>
    private const string PrimaryLabel = "primary_label";

    /// <summary>Attached label used by the fixture.</summary>
    private const string AttachedLabel = "attached_label";

    /// <summary>Second used by the fixture.</summary>
    private const int Second = 2;

    /// <summary>Third used by the fixture.</summary>
    private const int Third = 3;

    /// <summary>Joins same-named primary and attached tables while preserving unmatched rows and null keys.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task PrimaryAndAttachedLeftJoinUsesExplicitAliases()
    {
        var token = CancellationToken.None;
        var primary = new Database();
        var attached = new Database();
        _ = await primary.ExecuteBatchAsync("CREATE TABLE items (id INTEGER, label VARCHAR); INSERT INTO items VALUES (1, 'one'), (2, 'two'), (NULL, 'no key')", token);
        _ = await attached.ExecuteBatchAsync("CREATE TABLE items (id INTEGER, label VARCHAR); INSERT INTO items VALUES (2, 'matched'), (3, 'other'), (NULL, 'null key')", token);
        await using var connection = new DatabaseConnection(primary);
        await connection.AttachAsync("archive", attached, false, token);

        const string sql = "SELECT p.label AS primary_label, a.label AS attached_label FROM items p"
            + " LEFT JOIN archive.items a ON p.id = a.id ORDER BY p.label";
        var rows = await connection.QuerySql(sql, token).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Third);
        await Assert.That(rows[0][PrimaryLabel]).IsEqualTo("no key");
        await Assert.That(rows[0][AttachedLabel]).IsNull();
        await Assert.That(rows[1][PrimaryLabel]).IsEqualTo("one");
        await Assert.That(rows[1][AttachedLabel]).IsNull();
        await Assert.That(rows[2][PrimaryLabel]).IsEqualTo("two");
        await Assert.That(rows[2][AttachedLabel]).IsEqualTo("matched");
    }

    /// <summary>Filters a join between two attached catalogs with matching relation names.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task AttachedCatalogsJoinAndFilterIndependently()
    {
        var token = CancellationToken.None;
        var primary = new Database();
        var east = new Database();
        var west = new Database();
        _ = await east.ExecuteBatchAsync(
            "CREATE SCHEMA sales; CREATE TABLE sales.items (id INTEGER, label VARCHAR); INSERT INTO sales.items VALUES (1, 'east one'), (2, 'east two'), (3, 'east three')",
            token);
        _ = await west.ExecuteBatchAsync(
            "CREATE SCHEMA sales; CREATE TABLE sales.items (id INTEGER, label VARCHAR); INSERT INTO sales.items VALUES (1, 'west one'), (2, 'west two'), (3, 'west three')",
            token);
        await using var connection = new DatabaseConnection(primary);
        await connection.AttachAsync("east", east, false, token);
        await connection.AttachAsync("west", west, false, token);

        const string sql = "SELECT e.id AS item_id, e.label AS east_label, w.label AS west_label"
            + " FROM east.sales.items e JOIN west.sales.items w ON e.id = w.id"
            + " WHERE e.id >= 2 AND w.id < 4 ORDER BY item_id";
        var rows = await connection.QuerySql(sql, token).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Second);
        await Assert.That(rows[0]["item_id"]).IsEqualTo(Second);
        await Assert.That(rows[0]["east_label"]).IsEqualTo("east two");
        await Assert.That(rows[0]["west_label"]).IsEqualTo("west two");
        await Assert.That(rows[1]["item_id"]).IsEqualTo(Third);
        await Assert.That(rows[1]["east_label"]).IsEqualTo("east three");
        await Assert.That(rows[1]["west_label"]).IsEqualTo("west three");
    }
}
