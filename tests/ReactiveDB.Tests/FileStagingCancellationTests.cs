// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation after asynchronous staging without publishing partial state.</summary>
public sealed class FileStagingCancellationTests
{
    /// <summary>Compaction boundary and number of seed commits.</summary>
    private const int CheckpointBoundary = 2;

    /// <summary>Cancellation during serialization never invokes the asynchronous staging writer.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task SerializationCancellationSkipsWriter()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "encoding.dbrx");
        try
        {
            var items = new TableDefinition<int, int>("items", static row => row);
            using var barrier = new Barrier(CheckpointBoundary);
            var converter = new JournalBarrierConverter(barrier);
            var options = new System.Text.Json.JsonSerializerOptions { Converters = { converter } };
            var schema = new DatabaseSchema().Register(items, new StorageJsonContext(options).Int32Array);
            await using (var seed = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
            {
                _ = await seed.WriteAsync(
                    async (transaction, token) =>
                    {
                        _ = await transaction.Create(items).InsertAsync([1], token);
                    },
                    CancellationToken.None);
            }

            var calls = 0;
            await using var database = await DatabaseFile.OpenCoreAsync(
                path,
                schema,
                (_, _, _) =>
                {
                    calls++;
                    return ValueTask.CompletedTask;
                },
                CancellationToken.None);
            using var cancellation = new CancellationTokenSource();
            converter.Arm();
            var checkpoint = Task.Run(async () => await database.CheckpointAsync(cancellation.Token));
            converter.Meet();
            await cancellation.CancelAsync();
            converter.Meet();
            await Assert.That(async () => await checkpoint).Throws<OperationCanceledException>();
            await Assert.That(calls).IsEqualTo(0);
            await Assert.That(Directory.GetFiles(directory.FullName, "*.tmp")).IsEmpty();
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Cancellation cannot publish a first checkpoint, journal segment, or compaction.</summary>
    /// <param name="boundary">Zero for creation, one for append, two for compaction.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    public async Task CompletedStagingIsNotPublication(int boundary)
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "staging.dbrx");
        try
        {
            if (boundary != 0)
            {
                await using var seed = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
                _ = await seed.ExecuteSqlAsync("CREATE TABLE items (id INTEGER)", CancellationToken.None);
                _ = await seed.ExecuteSqlAsync("INSERT INTO items VALUES (1)", CancellationToken.None);
            }

            var checkpoint = File.Exists(path) ? await File.ReadAllBytesAsync(path) : [];
            using var cancellation = new CancellationTokenSource();
            await using (var database = await DatabaseFile.OpenCoreAsync(
                path,
                new(),
                (temporary, payload, token) => StageAndCancelAsync(temporary, payload, cancellation, token),
                CancellationToken.None))
            {
                var before = database.Current;
                await Assert.That(async () =>
                {
                    if (boundary == CheckpointBoundary)
                    {
                        await database.CheckpointAsync(cancellation.Token);
                    }
                    else
                    {
                        _ = await database.ExecuteSqlAsync(boundary == 0 ? "CREATE TABLE items (id INTEGER)" : "INSERT INTO items VALUES (2)", cancellation.Token);
                    }
                }).Throws<OperationCanceledException>();
                await Assert.That(ReferenceEquals(before, database.Current)).IsTrue();
                await Assert.That(Directory.GetFiles(directory.FullName, "*.tmp", SearchOption.AllDirectories)).IsEmpty();
                await Assert.That(File.Exists(path)).IsEqualTo(boundary != 0);
                if (boundary != 0)
                {
                    await Assert.That((await File.ReadAllBytesAsync(path)).SequenceEqual(checkpoint)).IsTrue();
                    await Assert.That(Directory.GetFiles($"{path}.wal", "*.wal").Length).IsEqualTo(1);
                }
            }

            await using var recovered = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            await Assert.That(recovered.Current.Version).IsEqualTo(boundary == 0 ? 0L : CheckpointBoundary);
            if (boundary != 0)
            {
                var row = await recovered.Current.QuerySql("SELECT COUNT(*) AS n FROM items", CancellationToken.None).SingleAsync();
                await Assert.That(row["n"]).IsEqualTo(1L);
            }
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>A missing staging writer fails before taking the database lease.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public async Task MissingWriterIsRejected() =>
        await Assert.That(static async () => await DatabaseFile.OpenCoreAsync("unused.dbrx", new(), null!, CancellationToken.None)).Throws<ArgumentNullException>();

    /// <summary>A missing paged staging writer fails before taking the database lease.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public async Task MissingPageWriterIsRejected() =>
        await Assert.That(static async () => await DatabaseFile.OpenCoreAsync("unused.dbrx", new(), DatabaseFile.WriteFileAsync, null!, CancellationToken.None)).Throws<ArgumentNullException>();

    /// <summary>Completes durable output before requesting cancellation.</summary>
    /// <param name="temporary">Staged destination.</param>
    /// <param name="payload">Serialized database.</param>
    /// <param name="cancellation">Cancellation source.</param>
    /// <param name="token">Output token.</param>
    /// <returns>Staging completion.</returns>
    private static async ValueTask StageAndCancelAsync(string temporary, ReadOnlyMemory<byte> payload, CancellationTokenSource cancellation, CancellationToken token)
    {
        const int bufferSize = 4096;
        await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize, FileOptions.Asynchronous | FileOptions.WriteThrough))
        {
            await stream.WriteAsync(SHA256.HashData(payload.Span), token);
            await stream.WriteAsync(payload, token);
            await stream.FlushAsync(token);
        }

        await cancellation.CancelAsync();
    }
}
