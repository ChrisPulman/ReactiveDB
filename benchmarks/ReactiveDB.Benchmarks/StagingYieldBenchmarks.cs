// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures durable staging across the synchronous work threshold.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Rows = {Rows}")]
public class StagingYieldBenchmarks
{
    /// <summary>Persisted integer mapping.</summary>
    private static readonly TableDefinition<int, int> Items = new("items", static row => row);

    /// <summary>Isolated files owned by this benchmark.</summary>
    private DirectoryInfo _directory = null!;

    /// <summary>Open database with a stable row population.</summary>
    private DatabaseFile _database = null!;

    /// <summary>Gets or sets the number of serialized rows.</summary>
    [Params(1, 256, 100_000)]
    public int Rows { get; set; }

    /// <summary>Creates the typed checkpoint outside measurement.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _directory = Directory.CreateTempSubdirectory();
        var schema = new DatabaseSchema().Register(Items, JournalJsonContext.Default.Int32Array);
        _database = await DatabaseFile.OpenAsync(Path.Combine(_directory.FullName, "staging.dbrx"), schema, CancellationToken.None).ConfigureAwait(false);
        _ = await _database.WriteAsync(
            async (transaction, token) =>
            {
                _ = await transaction.Create(Items).InsertAsync(Enumerable.Range(0, Rows), token).ConfigureAwait(false);
            },
            CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>Serializes and publishes a full checkpoint.</summary>
    /// <returns>Durable compaction completion.</returns>
    [Benchmark]
    public async Task CheckpointAsync() => await _database.CheckpointAsync(CancellationToken.None).ConfigureAwait(false);

    /// <summary>Serializes a journal replacing the same keys.</summary>
    /// <returns>Published version.</returns>
    [Benchmark]
    public async Task<long> JournalAsync() =>
        await _database.WriteAsync(
            async (transaction, token) =>
            {
                _ = await transaction.Open(Items).UpsertAsync(Enumerable.Range(0, Rows), token).ConfigureAwait(false);
            },
            CancellationToken.None).ConfigureAwait(false);

    /// <summary>Releases the lease and removes temporary storage.</summary>
    /// <returns>Cleanup completion.</returns>
    [GlobalCleanup]
    public async Task CleanupAsync()
    {
        await _database.DisposeAsync().ConfigureAwait(false);
        _directory.Delete(true);
    }
}
