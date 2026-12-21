// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks write ownership after selecting an attached catalog with USE.</summary>
public sealed class SqlCatalogUseWriteTests
{
    /// <summary>Shared SELECT value FROM items test text.</summary>
    private const string SelectValueFromItemsText = "SELECT value FROM items";

    /// <summary>Shared value test text.</summary>
    private const string ValueText = "value";

    /// <summary>Shared changed test text.</summary>
    private const string ChangedText = "changed";

    /// <summary>Unqualified writes and RETURNING operate only on the selected catalog and schema.</summary>
    /// <param name="selection">USE target.</param>
    /// <param name="schema">Expected owning schema.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("archive", "main")]
    [Arguments("archive.reporting", "reporting")]
    public async Task SelectedCatalogOwnsWrites(string selection, string schema)
    {
        var primary = new Database();
        var attached = new Database();
        await SetupAsync(primary, "CREATE TABLE items (id INTEGER PRIMARY KEY, value VARCHAR); INSERT INTO items VALUES (1, 'primary')");
        await SetupAsync(attached, "CREATE SCHEMA reporting");
        await using var connection = new DatabaseConnection(primary);
        await connection.AttachAsync("archive", attached, false, CancellationToken.None);
        _ = await connection.ExecuteSqlAsync($"USE {selection}", CancellationToken.None);
        _ = await connection.ExecuteSqlAsync("CREATE TABLE items (id INTEGER PRIMARY KEY, value VARCHAR)", CancellationToken.None);
        _ = await connection.ExecuteSqlAsync("INSERT INTO items VALUES (1, 'inserted')", CancellationToken.None);
        _ = await connection.ExecuteSqlAsync("UPDATE items SET value = 'updated' WHERE id = 1", CancellationToken.None);
        await Assert.That(await ReadAsync(attached.Current, $"SELECT value FROM {schema}.items")).IsEqualTo("updated");
        await Assert.That(await ReadAsync(primary.Current, SelectValueFromItemsText)).IsEqualTo("primary");
        var inserted = await connection.ExecuteReturningAsync("INSERT INTO items VALUES (2, 'returned') RETURNING value", CancellationToken.None);
        await Assert.That(inserted[0][ValueText]).IsEqualTo("returned");
        var updated = await connection.ExecuteReturningAsync("UPDATE items SET value = 'changed' WHERE id = 2 RETURNING value", CancellationToken.None);
        await Assert.That(updated[0][ValueText]).IsEqualTo(ChangedText);
        var deleted = await connection.ExecuteReturningAsync("DELETE FROM items WHERE id = 2 RETURNING value", CancellationToken.None);
        await Assert.That(deleted[0][ValueText]).IsEqualTo(ChangedText);
        _ = await connection.ExecuteSqlAsync("DELETE FROM items WHERE id = 1", CancellationToken.None);
        await Assert.That(await ReadAsync(attached.Current, $"SELECT count(*) FROM {schema}.items")).IsEqualTo("0");
        _ = await connection.ExecuteSqlAsync("DROP TABLE items", CancellationToken.None);
        await Assert.That(async () => await ReadAsync(attached.Current, $"SELECT value FROM {schema}.items")).Throws<KeyNotFoundException>();
        await Assert.That(await ReadAsync(primary.Current, SelectValueFromItemsText)).IsEqualTo("primary");
    }

    /// <summary>Explicit primary catalog writes override USE while leaving the attached relation untouched.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExplicitPrimaryCatalogOverridesSelection()
    {
        var primary = new Database();
        var attached = new Database();
        await SetupAsync(attached, "CREATE TABLE items (id INTEGER PRIMARY KEY, value VARCHAR); INSERT INTO items VALUES (1, 'attached')");
        await using var connection = new DatabaseConnection(primary);
        await connection.AttachAsync("archive", attached, false, CancellationToken.None);
        _ = await connection.ExecuteSqlAsync("USE archive", CancellationToken.None);
        _ = await connection.ExecuteSqlAsync("CREATE TABLE reactivedb.main.items (id INTEGER PRIMARY KEY, value VARCHAR)", CancellationToken.None);
        _ = await connection.ExecuteSqlAsync("INSERT INTO reactivedb.main.items VALUES (1, 'primary')", CancellationToken.None);
        var changed = await connection.ExecuteReturningAsync("UPDATE reactivedb.main.items SET value = 'changed' RETURNING value", CancellationToken.None);
        await Assert.That(changed[0][ValueText]).IsEqualTo(ChangedText);
        await Assert.That(await ReadAsync(primary.Current, SelectValueFromItemsText)).IsEqualTo(ChangedText);
        await Assert.That(await ReadAsync(attached.Current, SelectValueFromItemsText)).IsEqualTo("attached");
        _ = await connection.ExecuteSqlAsync("DELETE FROM reactivedb.main.items", CancellationToken.None);
        _ = await connection.ExecuteSqlAsync("DROP TABLE reactivedb.main.items", CancellationToken.None);
        await Assert.That(async () => await ReadAsync(primary.Current, SelectValueFromItemsText)).Throws<KeyNotFoundException>();
        await Assert.That(await ReadAsync(attached.Current, SelectValueFromItemsText)).IsEqualTo("attached");
    }

    /// <summary>Incomplete commands leave the selected database unchanged.</summary>
    /// <param name="sql">Malformed statement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("-- empty statement")]
    [Arguments("INSERT INTO scratch.")]
    public async Task IncompleteCommandIsRejected(string sql)
    {
        var attached = new Database();
        await using var connection = new DatabaseConnection(new Database());
        await connection.AttachAsync("scratch", attached, false, CancellationToken.None);
        _ = await connection.ExecuteSqlAsync("USE scratch", CancellationToken.None);
        var before = attached.Current;
        await Assert.That(async () => await connection.ExecuteSqlAsync(sql, CancellationToken.None)).Throws<FormatException>();
        await Assert.That(ReferenceEquals(before, attached.Current)).IsTrue();
    }
}
