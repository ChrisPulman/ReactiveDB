// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures SQL checkpoint dispatch and checkpoint publication.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Version = {_database.Current.Version}")]
public class SqlCheckpointBenchmarks
{
    /// <summary>Owns the temporary database path.</summary>
    private DirectoryInfo _directory = null!;

    /// <summary>Database used for repeated checkpoints.</summary>
    private DatabaseFile _database = null!;

    /// <summary>Creates the file-backed catalog.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task Setup()
    {
        _directory = Directory.CreateTempSubdirectory();
        _database = await DatabaseFile.OpenAsync(Path.Combine(_directory.FullName, "bench.dbrx"), new(), CancellationToken.None);
        _ = await _database.ExecuteSqlAsync("CREATE TABLE items (id INTEGER)", CancellationToken.None);
    }

    /// <summary>Measures the direct checkpoint API.</summary>
    /// <returns>Checkpoint completion.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask Direct() => _database.CheckpointAsync(CancellationToken.None);

    /// <summary>Measures the SQL form and returns its affected-row count.</summary>
    /// <returns>The affected-row count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Sql() => _database.ExecuteSqlAsync("CHECKPOINT", CancellationToken.None);

    /// <summary>Releases the file and temporary directory.</summary>
    /// <returns>Cleanup completion.</returns>
    [GlobalCleanup]
    public async Task Cleanup()
    {
        await _database.DisposeAsync();
        _directory.Delete(true);
    }
}
