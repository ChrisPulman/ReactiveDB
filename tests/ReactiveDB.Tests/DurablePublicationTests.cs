// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using TUnit.Assertions.Enums;

namespace ReactiveDB.Tests;

/// <summary>Checks that backup, restore, Parquet export, and table snapshots publish only through the stable-storage barrier.</summary>
public sealed class DurablePublicationTests
{
    /// <summary>Windows ERROR_ACCESS_DENIED, reported by scripted failures.</summary>
    private const int AccessDenied = 5;

    /// <summary>Text identifying an indeterminate publication.</summary>
    private const string Indeterminate = "indeterminate";

    /// <summary>Staged file search pattern.</summary>
    private const string Staged = "*.tmp";

    /// <summary>Second table row.</summary>
    private const int Second = 2;

    /// <summary>Original destination bytes.</summary>
    private static readonly byte[] Original = [1, 2, 3];

    /// <summary>Replacement destination bytes.</summary>
    private static readonly byte[] Replacement = [4, 5];

    /// <summary>Publishes only after the file barrier and reports a failed directory barrier as indeterminate.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task PublishesThroughBarriers()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var staged = Path.Combine(directory.FullName, "staged.tmp");
            var destination = Path.Combine(directory.FullName, "final.bin");
            await File.WriteAllBytesAsync(staged, Original);
            var calls = new ScriptedBarrierCalls { Error = AccessDenied, FailFiles = true };
            var barrier = new StorageBarrier(calls);
            await Assert.That(() => barrier.Publish(staged, destination, overwrite: false)).Throws<IOException>();
            await Assert.That(File.Exists(destination)).IsFalse();
            await Assert.That(File.Exists(staged)).IsTrue();

            calls.FailFiles = false;
            barrier.Publish(staged, destination, overwrite: false);
            await Assert.That(calls.Files).IsEqualTo(1);
            await Assert.That(calls.Flushed).IsEquivalentTo([directory.FullName], CollectionOrdering.Matching);
            await Assert.That(File.Exists(staged)).IsFalse();

            await File.WriteAllBytesAsync(staged, Replacement);
            calls.FailDirectory = static _ => true;
            var error = await Assert.That(() => barrier.Publish(staged, destination, overwrite: true)).Throws<IOException>();
            await Assert.That(error!.Message).Contains(Indeterminate);
            await Assert.That(error.InnerException).IsNotNull();
            await Assert.That(await File.ReadAllBytesAsync(destination)).IsEquivalentTo(Replacement, CollectionOrdering.Matching);
            await Assert.That(calls.Leaked).IsEqualTo(0);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Publishes backups and restored databases only through the barrier.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task BacksUpAndRestoresThroughBarriers()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var backup = Path.Combine(directory.FullName, "backup.dbrx");
            var restored = Path.Combine(directory.FullName, "restored.dbrx");
            await using (var database = await DatabaseFile.OpenAsync(Path.Combine(directory.FullName, "source.dbrx"), new(), CancellationToken.None))
            {
                _ = await database.ExecuteSqlAsync("CREATE TABLE items (id INTEGER)", CancellationToken.None);
                var calls = new ScriptedBarrierCalls { Error = AccessDenied, FailFiles = true };
                await Assert.That(async () => await DatabaseBackup.WriteAsync(database.Current, backup, new(), new StorageBarrier(calls), CancellationToken.None)).Throws<IOException>();
                await Assert.That(File.Exists(backup)).IsFalse();

                calls = new() { Error = AccessDenied, FailDirectory = static _ => true };
                var error = await Assert.That(async () => await DatabaseBackup.WriteAsync(database.Current, backup, new(), new StorageBarrier(calls), CancellationToken.None)).Throws<IOException>();
                await Assert.That(error!.Message).Contains(Indeterminate);
                await Assert.That(File.Exists(backup)).IsTrue();
            }

            await using var source = File.OpenRead(backup);
            var failing = new ScriptedBarrierCalls { Error = AccessDenied, FailFiles = true };
            await Assert.That(async () => await DatabaseRestore.RestoreAsync(source, restored, new(), new StorageBarrier(failing), CancellationToken.None)).Throws<IOException>();
            await Assert.That(File.Exists(restored)).IsFalse();

            source.Position = 0;
            var directoryBarrier = new StorageBarrier(new ScriptedBarrierCalls { Error = AccessDenied, FailDirectory = static _ => true });
            var restoreError = await Assert.That(async () => await DatabaseRestore.RestoreAsync(source, restored, new(), directoryBarrier, CancellationToken.None)).Throws<IOException>();
            await Assert.That(restoreError!.Message).Contains(Indeterminate);
            await using (var database = await DatabaseFile.OpenAsync(restored, new(), CancellationToken.None))
            {
                await Assert.That(database.Current.Version).IsEqualTo(1L);
            }

            await Assert.That(Directory.GetFiles(directory.FullName, Staged)).IsEmpty();
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Replaces Parquet exports and table snapshots only through the barrier.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ReplacesExportsThroughBarriers()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var export = Path.Combine(directory.FullName, "data.parquet");
            var snapshot = Path.Combine(directory.FullName, "table.json");
            await File.WriteAllBytesAsync(export, Original);
            await File.WriteAllBytesAsync(snapshot, Original);
            var schema = new Dictionary<string, Type> { ["value"] = typeof(int) };
            var table = new Table<int, int>(static row => row);
            _ = await table.InsertAsync([1, Second]);

            var calls = new ScriptedBarrierCalls { Error = AccessDenied, FailFiles = true };
            await Assert.That(async () => await Parquet.ExportAsync(Rows(), schema, export, new(calls), CancellationToken.None)).Throws<IOException>();
            await Assert.That(async () => await TableStorage.SaveAsync(table, snapshot, StorageJsonContext.Default.Int32Array, new(calls), CancellationToken.None)).Throws<IOException>();
            await Assert.That(await File.ReadAllBytesAsync(export)).IsEquivalentTo(Original, CollectionOrdering.Matching);
            await Assert.That(await File.ReadAllBytesAsync(snapshot)).IsEquivalentTo(Original, CollectionOrdering.Matching);

            calls = new() { Error = AccessDenied, FailDirectory = static _ => true };
            var exportError = await Assert.That(async () => await Parquet.ExportAsync(Rows(), schema, export, new(calls), CancellationToken.None)).Throws<IOException>();
            var metadata = StorageJsonContext.Default.Int32Array;
            var saveError = await Assert.That(async () => await TableStorage.SaveAsync(table, snapshot, metadata, new(calls), CancellationToken.None)).Throws<IOException>();
            await Assert.That(exportError!.Message).Contains(Indeterminate);
            await Assert.That(saveError!.Message).Contains(Indeterminate);
            var loaded = await TableStorage.LoadAsync(snapshot, static row => row, StorageJsonContext.Default.Int32Array, CancellationToken.None);
            await Assert.That(loaded.Current.Rows.Count).IsEqualTo(Second);
            await Assert.That(await File.ReadAllBytesAsync(export)).IsNotEquivalentTo(Original, CollectionOrdering.Matching);
            await Assert.That(Directory.GetFiles(directory.FullName, Staged)).IsEmpty();
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Produces one Parquet row.</summary>
    /// <returns>Asynchronous rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows()
    {
        await Task.Yield();
        yield return new Dictionary<string, object?> { ["value"] = 1 };
    }
}
