// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares legacy and paged checkpoint publication.</summary>
[MemoryDiagnoser]
[InvocationCount(128)]
[System.Diagnostics.DebuggerDisplay("Rows = {RowCount}")]
public class PagedCheckpointBenchmarks
{
    /// <summary>Starting table size.</summary>
    private const int RowCount = 100_000;

    /// <summary>Persisted integer table.</summary>
    private static readonly TableDefinition<int, int> Numbers = new("numbers", static row => row);

    /// <summary>Isolated database directory.</summary>
    private DirectoryInfo _directory = null!;

    /// <summary>Database for a single benchmark.</summary>
    private DatabaseFile _file = null!;

    /// <summary>Creates the initial checkpoint outside measurement.</summary>
    /// <returns>The setup task.</returns>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _directory = Directory.CreateTempSubdirectory();
        var schema = new DatabaseSchema().Register(Numbers, JournalJsonContext.Default.Int32Array);
        _file = await DatabaseFile.OpenAsync(Path.Combine(_directory.FullName, "data.dbrx"), schema, CancellationToken.None).ConfigureAwait(false);
        _ = await _file.WriteAsync(
            static async (transaction, token) =>
            {
                _ = await transaction.Create(Numbers).InsertAsync(Enumerable.Range(0, RowCount), token).ConfigureAwait(false);
            },
            CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>Releases the file and removes this benchmark's data.</summary>
    /// <returns>The cleanup task.</returns>
    [GlobalCleanup]
    public async Task CleanupAsync()
    {
        await _file.DisposeAsync().ConfigureAwait(false);
        _directory.Delete(recursive: true);
    }

    /// <summary>Publishes a legacy checkpoint.</summary>
    /// <returns>Completion.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask LegacyCheckpoint() => _file.CheckpointAsync(CancellationToken.None);

    /// <summary>Publishes a paged checkpoint.</summary>
    /// <returns>Completion.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask PagedCheckpoint() => _file.CheckpointPagedAsync(CancellationToken.None);
}
