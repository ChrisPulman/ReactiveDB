// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;
using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Restores virtual expressions from declarations rather than persisted derived values.</summary>
public sealed class SqlGeneratedStorageTests
{
    /// <summary>Expected base width.</summary>
    private const int BaseWidth = 2;

    /// <summary>Replays base-cell mutations and rebuilds generated indexes and dependent views.</summary>
    /// <param name="keyed">Whether the table has a declared primary key.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RecoverAsync(bool keyed) => WithPathAsync(async path =>
    {
        await using (var db = await DatabaseFile.OpenAsync(path, new(), default))
        {
            _ = await db.ExecuteSqlAsync($"CREATE TABLE items(id INTEGER{(keyed ? " PRIMARY KEY" : string.Empty)}, doubled INTEGER GENERATED ALWAYS AS (amount * 2) VIRTUAL, amount INTEGER)", default);
            _ = await db.ExecuteSqlAsync("INSERT INTO items(id,amount) VALUES (1,3),(2,7)", default);
            _ = await db.ExecuteSqlAsync("CREATE UNIQUE INDEX generated_unique ON items(doubled)", default);
            _ = await db.ExecuteSqlAsync("CREATE INDEX generated_lookup ON items(doubled)", default);
            _ = await db.ExecuteSqlAsync("CREATE VIEW generated_view AS SELECT doubled FROM items", default);
            _ = await db.ExecuteSqlAsync("UPDATE items SET amount = 5 WHERE id = 1", default);
            _ = await db.ExecuteSqlAsync("DELETE FROM items WHERE id = 2", default);
            await Assert.That(await ReadAsync(db.Current, "SELECT doubled FROM generated_view")).IsEqualTo("10");
            await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO items(id,amount) VALUES (3,5)", default)).Throws<InvalidOperationException>();
        }

        await using (var db = await DatabaseFile.OpenAsync(path, new(), default))
        {
            await Assert.That(await ReadAsync(db.Current, "SELECT id FROM items WHERE doubled = 10")).IsEqualTo("1");
            await Assert.That(await ReadAsync(db.Current, "SELECT doubled FROM generated_view")).IsEqualTo("10");
            await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO items(id,amount) VALUES (3,5)", default)).Throws<InvalidOperationException>();
            _ = await db.ExecuteSqlAsync("INSERT INTO items(id,amount) VALUES (3,9)", default);
            await db.CheckpointAsync(default);
        }

        await Assert.That(await CatalogFormatGateTests.TagAsync(path)).IsEqualTo(RecoveryFraming.DeclarationCheckpoint);
        await using var restored = await DatabaseFile.OpenAsync(path, new(), default);
        await Assert.That(await ReadAsync(restored.Current, "SELECT doubled FROM generated_view ORDER BY doubled")).IsEqualTo("10,18");
        await Assert.That(async () => await restored.ExecuteSqlAsync("INSERT INTO items(id,amount) VALUES (4,9)", default)).Throws<InvalidOperationException>();
    });

    /// <summary>Full and delta row arrays omit generated cells, including deleted rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PayloadContainsOnlyBaseCellsAsync() => WithPathAsync(static async path =>
    {
        await using var db = await DatabaseFile.OpenAsync(path, new(), default);
        _ = await db.ExecuteSqlAsync("CREATE TABLE items(id INTEGER PRIMARY KEY, derived INTEGER GENERATED ALWAYS AS (id + amount), amount INTEGER)", default);
        _ = await db.ExecuteSqlAsync("INSERT INTO items(id,amount) VALUES (1,8)", default);
        await db.CheckpointAsync(default);
        using (var checkpoint = await JournalFiles.ReadAsync(path, default))
        {
            await Assert.That(checkpoint.RootElement[4][3][0].GetArrayLength()).IsEqualTo(BaseWidth);
        }

        _ = await db.ExecuteSqlAsync("UPDATE items SET amount = 9 WHERE id = 1", default);
        var update = Path.Combine($"{path}.wal", $"{db.Current.Version:D20}.wal");
        using (var segment = await JournalFiles.ReadAsync(update, default))
        {
            await Assert.That(segment.RootElement[0].GetString()).IsEqualTo(RecoveryFraming.DeclarationJournal);
            await Assert.That(segment.RootElement[5][3][0].GetArrayLength()).IsEqualTo(BaseWidth);
        }

        _ = await db.ExecuteSqlAsync("DELETE FROM items WHERE id = 1", default);
        var delete = Path.Combine($"{path}.wal", $"{db.Current.Version:D20}.wal");
        using var removed = await JournalFiles.ReadAsync(delete, default);
        await Assert.That(removed.RootElement[5][4][0].GetArrayLength()).IsEqualTo(BaseWidth);
    });

    /// <summary>Rejects a stored derived value rather than accepting a stale virtual cell.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsStoredGeneratedCellAsync()
    {
        using var malformed = JsonDocument.Parse("[\"items\",\"id INTEGER PRIMARY KEY, derived INTEGER GENERATED ALWAYS AS (id * 2)\",1,[[\"1\",\"2\"]]]");
        await Assert.That(() => SqlTableStorage.Read(malformed.RootElement, default)).Throws<InvalidDataException>();
    }

    /// <summary>Removal uses the feature journal version, then checkpoints return to the ordinary version.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DropReturnsToOrdinaryCheckpointAsync() => WithPathAsync(static async path =>
    {
        await using (var db = await DatabaseFile.OpenAsync(path, new(), default))
        {
            _ = await db.ExecuteSqlAsync("CREATE TABLE items(id INTEGER, doubled INTEGER GENERATED ALWAYS AS (id * 2))", default);
            _ = await db.ExecuteSqlAsync("DROP TABLE items", default);
            var segment = Path.Combine($"{path}.wal", $"{db.Current.Version:D20}.wal");
            await Assert.That(await CatalogFormatGateTests.TagAsync(segment)).IsEqualTo(RecoveryFraming.DeclarationJournal);
        }

        await using var reopened = await DatabaseFile.OpenAsync(path, new(), default);
        await Assert.That(async () => await ReadAsync(reopened.Current, "SELECT * FROM items")).Throws<KeyNotFoundException>();
        await reopened.CheckpointAsync(default);
        await Assert.That(await CatalogFormatGateTests.TagAsync(path)).IsEqualTo(RecoveryFraming.ZoneCheckpoint);
    });
}
