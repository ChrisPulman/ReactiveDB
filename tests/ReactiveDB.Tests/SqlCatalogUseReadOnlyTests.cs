// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks mutation routing after selecting a read-only attached catalog.</summary>
public sealed class SqlCatalogUseReadOnlyTests
{
    /// <summary>Shared value test text.</summary>
    private const string ValueText = "value";

    /// <summary>Unqualified mutations obey the selected catalog while explicit primary writes remain available.</summary>
    /// <param name="sql">Mutation to reject.</param>
    /// <param name="returning">Whether the statement returns mutated rows.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("CREATE TABLE other_items (id INTEGER)", false)]
    [Arguments("DROP TABLE items", false)]
    [Arguments("INSERT INTO items VALUES (2, 'blocked')", false)]
    [Arguments("UPDATE items SET value = 'blocked' WHERE id = 1", false)]
    [Arguments("DELETE FROM items WHERE id = 1", false)]
    [Arguments("INSERT INTO items VALUES (2, 'blocked') RETURNING *", true)]
    [Arguments("UPDATE items SET value = 'blocked' RETURNING *", true)]
    [Arguments("DELETE FROM items RETURNING *", true)]
    [Arguments("INSERT INTO reactivedb.main.items SELECT * FROM borrowed.main.items", false)]
    [Arguments("INSERT INTO items SELECT * FROM reactivedb.main.items", false)]
    public async Task SelectedReadOnlyCatalogRejectsWrites(string sql, bool returning)
    {
        var token = CancellationToken.None;
        var primary = new Database();
        var attached = new Database();
        const string create = "CREATE TABLE items (id INTEGER PRIMARY KEY, value VARCHAR)";
        _ = await primary.ExecuteSqlAsync(create, token);
        _ = await attached.ExecuteSqlAsync(create, token);
        _ = await primary.ExecuteSqlAsync("INSERT INTO items VALUES (1, 'primary')", token);
        _ = await attached.ExecuteSqlAsync("INSERT INTO items VALUES (1, 'attached')", token);
        await using var connection = new DatabaseConnection(primary);
        await connection.AttachAsync("borrowed", attached, true, token);
        _ = await connection.ExecuteSqlAsync("USE borrowed", token);
        var beforePrimary = primary.Current;
        var beforeAttached = attached.Current;
        if (returning)
        {
            await Assert.That(async () => await connection.ExecuteReturningAsync(sql, token)).Throws<InvalidOperationException>();
        }
        else
        {
            await Assert.That(async () => await connection.ExecuteSqlAsync(sql, token)).Throws<InvalidOperationException>();
        }

        await Assert.That(primary.Current).IsSameReferenceAs(beforePrimary);
        await Assert.That(attached.Current).IsSameReferenceAs(beforeAttached);
        var selected = await connection.QuerySql("SELECT value FROM items", token).SingleAsync(token);
        await Assert.That(selected[ValueText]).IsEqualTo("attached");
        _ = await connection.ExecuteSqlAsync("CREATE TABLE reactivedb.main.allowed (id INTEGER)", token);
        _ = await connection.ExecuteSqlAsync("INSERT INTO reactivedb.main.items VALUES (2, 'allowed')", token);
        _ = await connection.ExecuteSqlAsync("UPDATE reactivedb.main.items SET value = 'updated' WHERE id = 2", token);
        var writable = await connection.QuerySql("SELECT value FROM reactivedb.main.items WHERE id = 2", token).SingleAsync();
        await Assert.That(writable[ValueText]).IsEqualTo("updated");
        _ = await connection.ExecuteSqlAsync("DELETE FROM reactivedb.main.items WHERE id = 2", token);
        _ = await connection.ExecuteSqlAsync("DROP TABLE reactivedb.main.allowed", token);
        await Assert.That(attached.Current).IsSameReferenceAs(beforeAttached);
        var remaining = await connection.QuerySql("SELECT value FROM reactivedb.main.items", token).SingleAsync();
        await Assert.That(remaining[ValueText]).IsEqualTo("primary");
    }
}
