// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks overlapping durable writes and stable snapshots.</summary>
public sealed class ConcurrentFileDrillTests
{
    /// <summary>Expected rows after one winning commit.</summary>
    private const int ExpectedRows = 2;

    /// <summary>Number of overlapping writers.</summary>
    private const int Writers = 4;

    /// <summary>Table used by the drill.</summary>
    private static readonly TableDefinition<int, int> Rows = new("rows", static id => id);

    /// <summary>Bounds every coordinated operation.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    /// <summary>Commits overlapping transactions while readers retain their original snapshot.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OverlappingWritersRecoverAfterCheckpoint()
    {
        var directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        _ = Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "concurrent.dbrx");
        var schema = new DatabaseSchema().Register(Rows, StorageJsonContext.Default.Int32Array);
        try
        {
            int winner;
            await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
            {
                _ = await database.WriteAsync(
                    static async (transaction, token) => { _ = await transaction.Create(Rows).InsertAsync([0], token); },
                    CancellationToken.None);
                var snapshot = database.Current;
                var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var arrived = new int[1];
                var tasks = new Task<bool>[Writers];
                for (var i = 0; i < Writers; i++)
                {
                    tasks[i] = WriteAsync(database, i + 1, ready, release, arrived);
                }

                await ready.Task.WaitAsync(Limit);
                var readers = new Task[Writers];
                for (var i = 0; i < readers.Length; i++)
                {
                    readers[i] = ReadAsync(database, snapshot);
                }

                await Task.WhenAll(readers).WaitAsync(Limit);
                release.SetResult();
                var outcomes = await Task.WhenAll(tasks).WaitAsync(Limit);
                await Assert.That(Array.FindAll(outcomes, static committed => committed).Length).IsEqualTo(1);
                winner = Array.IndexOf(outcomes, true) + 1;
                await Assert.That(database.Current.Open(Rows).Current.Rows.ContainsKey(winner)).IsTrue();
                await Assert.That(database.Current.Open(Rows).Current.Rows.Count).IsEqualTo(ExpectedRows);
                await Assert.That(snapshot.Open(Rows).Current.Rows.Count).IsEqualTo(1);
                await database.CheckpointAsync(CancellationToken.None);
            }

            await using var recovered = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None);
            await Assert.That(recovered.Current.Open(Rows).Current.Rows.Count).IsEqualTo(ExpectedRows);
            await Assert.That(recovered.Current.Open(Rows).Current.Rows.ContainsKey(winner)).IsTrue();
            await Assert.That(recovered.Current.Open(Rows).Current.Rows.ContainsKey(0)).IsTrue();
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    /// <summary>Coordinates one competing transaction.</summary>
    /// <param name="database">Shared file.</param>
    /// <param name="key">Inserted key.</param>
    /// <param name="ready">Arrival signal.</param>
    /// <param name="release">Commit signal.</param>
    /// <param name="arrived">Shared arrival count.</param>
    /// <returns>Whether this transaction won.</returns>
    private static async Task<bool> WriteAsync(DatabaseFile database, int key, TaskCompletionSource ready, TaskCompletionSource release, int[] arrived)
    {
        try
        {
            _ = await database.WriteAsync(
                async (transaction, token) =>
                {
                    _ = await transaction.Open(Rows).InsertAsync([key], token);
                    if (Interlocked.Increment(ref arrived[0]) == Writers)
                    {
                        ready.SetResult();
                    }

                    await release.Task.WaitAsync(Limit, token);
                },
                CancellationToken.None);
            return true;
        }
        catch (InvalidOperationException error) when (error.Message.StartsWith("Transaction conflict.", StringComparison.Ordinal))
        {
            return false;
        }
    }

    /// <summary>Checks an independently captured snapshot.</summary>
    /// <param name="database">Shared file.</param>
    /// <param name="snapshot">Expected snapshot.</param>
    /// <returns>Completion.</returns>
    private static async Task ReadAsync(DatabaseFile database, DatabaseSnapshot snapshot)
    {
        var captured = database.Current;
        await Task.Yield();
        await Assert.That(captured.Version).IsEqualTo(snapshot.Version);
        await Assert.That(captured.Open(Rows).Current.Rows.Count).IsEqualTo(1);
    }
}
