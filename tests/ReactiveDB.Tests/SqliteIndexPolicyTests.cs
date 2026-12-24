// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that preview and import agree on selected explicit indexes.</summary>
public sealed class SqliteIndexPolicyTests
{
    /// <summary>Only the selected table's supported indexes are returned and restored.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SelectedIndexes()
    {
        var token = CancellationToken.None;
        const string items = "items";
        const int expectedIndexes = 2;
        await using var stream = SqliteImportedIndexTests.Fixture();
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, token);
        var preview = await SqliteMigration.InspectIndexesAsync(source, [items], token);
        await Assert.That(preview.Count).IsEqualTo(expectedIndexes);
        foreach (var result in preview)
        {
            await Assert.That(result.CanRebuild).IsTrue();
            await Assert.That(result.Index.TableName).IsEqualTo(items);
        }

        var database = new Database();
        await Assert.That(async () => await SqliteMigration.ImportTablesAsync(database, source, [], 1, (SqliteIndexImportMode)(-1), token)).Throws<ArgumentOutOfRangeException>();
        _ = await SqliteMigration.ImportTablesAsync(database, source, ["ITEMS"], 1, SqliteIndexImportMode.RequireAll, token);
        await Assert.That(string.Join(",", database.Current.Names)).IsEqualTo(items);
    }

    /// <summary>Rejecting a partial, computed or collated index leaves the destination unchanged.</summary>
    /// <param name="table">Unsupported table.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("partials")]
    [Arguments("expressions")]
    [Arguments("collations")]
    public async Task RejectsMixedSelection(string table)
    {
        var token = CancellationToken.None;
        await using var stream = new MemoryStream(SqliteSkippedIndexTests.Fixture());
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, token);
        string[] tables = ["automatic", table];
        var preview = await SqliteMigration.InspectIndexesAsync(source, tables, token);
        await Assert.That(preview.Count).IsEqualTo(1);
        await Assert.That(preview[0].Index.TableName).IsEqualTo(table);
        await Assert.That(preview[0].CanRebuild).IsFalse();
        var destination = new Database();
        var before = destination.Current;
        await Assert.That(async () => await SqliteMigration.ImportTablesAsync(destination, source, tables, 1, SqliteIndexImportMode.RequireAll, token)).Throws<NotSupportedException>();
        await Assert.That(destination.Current).IsSameReferenceAs(before);
    }

    /// <summary>Successful imports of automatic constraints survive a rejected import and reopen.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsBeforeDurablePublication()
    {
        const string automatic = "automatic";
        using var root = new TransferRoot();
        var path = root.Combine("index-policy.dbrx");
        var token = CancellationToken.None;
        await using var stream = new MemoryStream(SqliteSkippedIndexTests.Fixture());
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, token);
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await SqliteMigration.ImportTablesAsync(database, source, [automatic], 1, SqliteIndexImportMode.RequireAll, token);
            var before = database.Current;
            await Assert.That(async () => await SqliteMigration.ImportTablesAsync(database, source, [], 1, SqliteIndexImportMode.RequireAll, token)).Throws<NotSupportedException>();
            await Assert.That(database.Current).IsSameReferenceAs(before);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        await Assert.That(string.Join(",", restored.Current.Names)).IsEqualTo(automatic);
    }
}
