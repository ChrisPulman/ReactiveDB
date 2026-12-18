// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies bounded staging and publication ordering without timing assertions.</summary>
public sealed class StagingYieldTests
{
    /// <summary>Number of participants in a serialization rendezvous.</summary>
    private const int Participants = 2;

    /// <summary>A large serialization returns control before a codec waits for its caller.</summary>
    /// <param name="journal">Whether to serialize a journal instead of a checkpoint.</param>
    /// <param name="dispose">Whether the caller closes the database instead of cancelling.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task CallerCanStopPendingSerialization(bool journal, bool dispose)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "yield.dbrx");
            var definition = new TableDefinition<int, int>("items", static value => value);
            using var barrier = new Barrier(Participants);
            var converter = new JournalBarrierConverter(barrier);
            var options = new System.Text.Json.JsonSerializerOptions { Converters = { converter } };
            var schema = new DatabaseSchema().Register(definition, new StorageJsonContext(options).Int32Array);
            await using var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None);
            await SeedAsync(database, definition);
            var before = database.Current;
            using var cancellation = new CancellationTokenSource();
            converter.Arm();
            var pending = journal
                ? database.WriteAsync(
                    async (transaction, token) =>
                    {
                        _ = await transaction.Open(definition).InsertAsync(Enumerable.Range(StagingWork.SynchronousLimit, StagingWork.SynchronousLimit), token);
                    },
                    cancellation.Token).AsTask()
                : database.CheckpointAsync(cancellation.Token).AsTask();
            converter.Meet();
            if (dispose)
            {
                await database.DisposeAsync();
            }
            else
            {
                await cancellation.CancelAsync();
            }

            converter.Meet();
            if (dispose)
            {
                await Assert.That(async () => await pending).Throws<ObjectDisposedException>();
            }
            else
            {
                await Assert.That(async () => await pending).Throws<OperationCanceledException>();
            }

            await Assert.That(ReferenceEquals(before, database.Current)).IsTrue();
            await Assert.That(Directory.GetFiles(directory.FullName, "*.tmp", SearchOption.AllDirectories)).IsEmpty();
            await database.DisposeAsync();
            await using var recovered = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None);
            await Assert.That(recovered.Current.Version).IsEqualTo(before.Version);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Work aggregates tables and uses journal changes rather than all stored rows.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task EstimatesCheckpointAndJournalWork()
    {
        var basis = new DatabaseSnapshot(0, System.Collections.Immutable.ImmutableDictionary<string, ITableState>.Empty);
        var transaction = new DatabaseTransaction(basis, true);
        var first = new TableDefinition<int, int>("first", static value => value);
        var second = new TableDefinition<int, int>("second", static value => value);
        const int half = StagingWork.SynchronousLimit / 2;
        _ = await transaction.Create(first).InsertAsync(Enumerable.Range(0, half), CancellationToken.None);
        _ = await transaction.Create(second).InsertAsync(Enumerable.Range(0, half), CancellationToken.None);
        var snapshot = transaction.Freeze();
        await Assert.That(StagingWork.RequiresYield(snapshot, null, CancellationToken.None)).IsTrue();
        await Assert.That(StagingWork.RequiresYield(snapshot, transaction, CancellationToken.None)).IsTrue();
        var small = new DatabaseTransaction(snapshot, true);
        _ = await small.Open(first).InsertAsync([half], CancellationToken.None);
        await Assert.That(StagingWork.RequiresYield(small.Freeze(), small, CancellationToken.None)).IsFalse();
        await Assert.That(StagingWork.RequiresYield(basis, null, CancellationToken.None)).IsFalse();
        await Assert.That(static () => StagingWork.RequiresYield(null!, null, CancellationToken.None)).Throws<ArgumentNullException>();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(() => StagingWork.RequiresYield(snapshot, null, cancellation.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Large drop-only journals and SQL tables contribute to the same budget.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task SqlAndDroppedTableWorkIsCounted()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE items AS SELECT i FROM range(256) t(i)", CancellationToken.None);
        await Assert.That(StagingWork.RequiresYield(database.Current, null, CancellationToken.None)).IsTrue();
        var tables = System.Collections.Immutable.ImmutableDictionary.CreateBuilder<string, ITableState>();
        for (var index = 0; index < StagingWork.SynchronousLimit; index++)
        {
            tables.Add($"view{index}", new SqlView("SELECT 1", ["value"]));
        }

        var snapshot = new DatabaseSnapshot(1, tables.ToImmutable());
        await Assert.That(StagingWork.RequiresYield(snapshot, null, CancellationToken.None)).IsTrue();
        var transaction = new DatabaseTransaction(snapshot, true);
        foreach (var name in snapshot.Names)
        {
            transaction.Drop(name);
        }

        await Assert.That(StagingWork.RequiresYield(transaction.Freeze(), transaction, CancellationToken.None)).IsTrue();
    }

    /// <summary>Persists enough rows to cross the staging threshold.</summary>
    /// <param name="database">File database to seed.</param>
    /// <param name="definition">Registered integer mapping.</param>
    /// <returns>Setup completion.</returns>
    private static async Task SeedAsync(DatabaseFile database, TableDefinition<int, int> definition) =>
        _ = await database.WriteAsync(
            async (transaction, token) =>
            {
                _ = await transaction.Create(definition).InsertAsync(Enumerable.Range(0, StagingWork.SynchronousLimit), token);
            },
            CancellationToken.None);
}
