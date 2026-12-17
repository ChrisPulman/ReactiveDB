// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures checkpoint staging and its cancellation checks.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Version = {_database.Current.Version}")]
public class FileCancellationBenchmarks
{
    /// <summary>Isolated checkpoint directory.</summary>
    private DirectoryInfo _directory = null!;

    /// <summary>Opened checkpoint owner.</summary>
    private DatabaseFile _database = null!;

    /// <summary>Creates a populated durable checkpoint.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _directory = Directory.CreateTempSubdirectory();
        _database = await DatabaseFile.OpenAsync(Path.Combine(_directory.FullName, "checkpoint.dbrx"), new(), CancellationToken.None).ConfigureAwait(false);
        _ = await _database.ExecuteSqlAsync("CREATE TABLE items AS SELECT i AS id FROM range(1000) t(i)", CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>Serializes, flushes and atomically publishes a checkpoint.</summary>
    /// <returns>Checkpoint completion.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask CheckpointAsync() => _database.CheckpointAsync(CancellationToken.None);

    /// <summary>Releases the lease and temporary directory.</summary>
    /// <returns>Cleanup completion.</returns>
    [GlobalCleanup]
    public async Task CleanupAsync()
    {
        await _database.DisposeAsync().ConfigureAwait(false);
        _directory.Delete(true);
    }
}
