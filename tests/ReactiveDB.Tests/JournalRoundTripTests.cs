// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises journal replay and checkpoint compaction.</summary>
public sealed class JournalRoundTripTests
{
    /// <summary>Test value for DeletedKey.</summary>
    private const int DeletedKey = 2;

    /// <summary>Test value for OriginalKey.</summary>
    private const int OriginalKey = 7;

    /// <summary>Test value for AddedKey.</summary>
    private const int AddedKey = 8;

    /// <summary>Test value for RecreatedKey.</summary>
    private const int RecreatedKey = 9;

    /// <summary>Test value for ReplacementKey.</summary>
    private const int ReplacementKey = 10;

    /// <summary>Number of rows in the initial checkpoint.</summary>
    private const int RowCount = 2000;

    /// <summary>Replacement key outside the initial range.</summary>
    private const int MovedKey = 3000;

    /// <summary>First persisted table.</summary>
    private static readonly TableDefinition<int, int> First = new("first", static row => row);

    /// <summary>Second persisted table.</summary>
    private static readonly TableDefinition<int, int> Second = new("second", static row => row);

    /// <summary>Table created by a journal entry.</summary>
    private static readonly TableDefinition<int, int> Added = new("added", static row => row);

    /// <summary>Table created empty by a journal entry.</summary>
    private static readonly TableDefinition<int, int> Empty = new("empty", static row => row);

    /// <summary>Replays row and catalog changes, compacts them and writes again after reopening.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task JournalChangesRoundTrip() => WithPathAsync(static async path =>
    {
        var schema = new DatabaseSchema()
            .Register(First, StorageJsonContext.Default.Int32Array)
            .Register(Second, StorageJsonContext.Default.Int32Array)
            .Register(Added, StorageJsonContext.Default.Int32Array)
            .Register(Empty, StorageJsonContext.Default.Int32Array);
        long changedVersion;
        long untouchedVersion;
        long checkpointLength;
        await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
        {
            _ = await database.WriteAsync(
                static async (transaction, token) =>
                {
                    _ = await transaction.Create(First).InsertAsync(Enumerable.Range(0, RowCount), token);
                    _ = await transaction.Create(Second).InsertAsync([OriginalKey], token);
                },
                CancellationToken.None);
            checkpointLength = new FileInfo(path).Length;
            untouchedVersion = database.Current.Open(Second).Current.Version;
            _ = await database.WriteAsync(
                static async (transaction, token) =>
                {
                    var table = transaction.Open(First);
                    _ = await table.UpdateAsync(static row => row == 1, static _ => MovedKey, token);
                    _ = await table.DeleteAsync(static row => row == DeletedKey, token);
                },
                CancellationToken.None);
            changedVersion = database.Current.Version;
            var journal = Path.Combine($"{path}.wal", $"{changedVersion:D20}.wal");
            await Assert.That(File.Exists(journal)).IsTrue();
            await Assert.That(new FileInfo(journal).Length < checkpointLength).IsTrue();
        }

        await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
        {
            await Assert.That(database.Current.Version).IsEqualTo(changedVersion);
            await Assert.That(database.Current.Open(First).Current.Rows.ContainsKey(1)).IsFalse();
            await Assert.That(database.Current.Open(First).Current.Rows.ContainsKey(DeletedKey)).IsFalse();
            await Assert.That(database.Current.Open(First).Current.Rows[MovedKey]).IsEqualTo(MovedKey);
            await Assert.That(database.Current.Open(First).Current.Rows.Count).IsEqualTo(RowCount - 1);
            await Assert.That(database.Current.Open(Second).Current.Version).IsEqualTo(untouchedVersion);
            await Assert.That(database.Current.Open(Second).Current.Rows[OriginalKey]).IsEqualTo(OriginalKey);
            _ = await database.WriteAsync(
                static async (transaction, token) =>
                {
                    _ = transaction.Create(Empty);
                    _ = await transaction.Create(Added).InsertAsync([AddedKey], token);
                    transaction.Drop(Second.Name);
                },
                CancellationToken.None);
            changedVersion = database.Current.Version;
            await Assert.That(File.Exists(Path.Combine($"{path}.wal", $"{changedVersion:D20}.wal"))).IsTrue();
        }

        await VerifyCompactionAsync(path, schema, changedVersion);
    });

    /// <summary>Verifies catalog changes and compaction before applying another write.</summary>
    /// <param name="path">Database file.</param>
    /// <param name="schema">Recovery mappings.</param>
    /// <param name="changedVersion">Most recent version.</param>
    /// <returns>The test task.</returns>
    private static async Task VerifyCompactionAsync(string path, DatabaseSchema schema, long changedVersion)
    {
        await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
        {
            await Assert.That(database.Current.Version).IsEqualTo(changedVersion);
            await Assert.That(database.Current.Names).DoesNotContain(Second.Name);
            await Assert.That(database.Current.Open(Empty).Current.Rows.IsEmpty).IsTrue();
            await Assert.That(database.Current.Open(Added).Current.Rows[AddedKey]).IsEqualTo(AddedKey);
            _ = await database.WriteAsync(
                static async (transaction, token) =>
                {
                    _ = await transaction.Create(Second).InsertAsync([RecreatedKey], token);
                    transaction.Drop(Added.Name);
                    _ = await transaction.Create(Added).InsertAsync([ReplacementKey], token);
                },
                CancellationToken.None);
            changedVersion = database.Current.Version;
        }

        await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
        {
            await Assert.That(database.Current.Version).IsEqualTo(changedVersion);
            await Assert.That(database.Current.Open(Second).Current.Rows[RecreatedKey]).IsEqualTo(RecreatedKey);
            await Assert.That(database.Current.Open(Added).Current.Rows.ContainsKey(AddedKey)).IsFalse();
            await Assert.That(database.Current.Open(Added).Current.Rows[ReplacementKey]).IsEqualTo(ReplacementKey);
            await Assert.That(database.Current.Open(First).Current.Rows[MovedKey]).IsEqualTo(MovedKey);
            await database.CheckpointAsync(CancellationToken.None);
            await Assert.That(Directory.Exists($"{path}.wal") && Directory.GetFiles($"{path}.wal", "*.wal").Length > 0).IsFalse();
        }

        await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
        {
            await Assert.That(database.Current.Version).IsEqualTo(changedVersion);
            await Assert.That(database.Current.Open(First).Current.Rows[MovedKey]).IsEqualTo(MovedKey);
            await Assert.That(database.Current.Open(Added).Current.Rows[ReplacementKey]).IsEqualTo(ReplacementKey);
            _ = await database.WriteAsync(
                static async (transaction, token) =>
                {
                    _ = await transaction.Open(First).InsertAsync([MovedKey + 1], token);
                },
                CancellationToken.None);
            changedVersion = database.Current.Version;
            await Assert.That(File.Exists(Path.Combine($"{path}.wal", $"{changedVersion:D20}.wal"))).IsTrue();
        }

        await using var restored = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None);
        await Assert.That(restored.Current.Version).IsEqualTo(changedVersion);
        await Assert.That(restored.Current.Open(First).Current.Rows[MovedKey + 1]).IsEqualTo(MovedKey + 1);
        await Assert.That(restored.Current.Open(Second).Current.Rows[RecreatedKey]).IsEqualTo(RecreatedKey);
    }

    /// <summary>Runs a test with an isolated temporary database path.</summary>
    /// <param name="action">The test action.</param>
    /// <returns>The test task.</returns>
    private static async Task WithPathAsync(Func<string, Task> action)
    {
        var directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        _ = Directory.CreateDirectory(directory);
        try
        {
            await action(Path.Combine(directory, "database.dbrx"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
