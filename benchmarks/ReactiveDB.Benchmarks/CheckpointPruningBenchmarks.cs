// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures checkpoint publication with captured journal cleanup spanning several batches.</summary>
[MemoryDiagnoser]
[InvocationCount(1)]
[System.Diagnostics.DebuggerDisplay("Segments = {SegmentCount}")]
public class CheckpointPruningBenchmarks
{
    /// <summary>Journal files restored before each measured checkpoint.</summary>
    private readonly Dictionary<string, byte[]> _segments = [];

    /// <summary>Isolated database directory.</summary>
    private DirectoryInfo _directory = null!;

    /// <summary>Database whose snapshot covers all restored segments.</summary>
    private DatabaseFile _database = null!;

    /// <summary>Gets or sets the journal backlog size.</summary>
    [Params(64, 257)]
    public int SegmentCount { get; set; }

    /// <summary>Commits a recoverable backlog outside measurement.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(_directory.FullName, "data.dbrx");
        _database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None).ConfigureAwait(false);
        _ = await _database.ExecuteSqlAsync("CREATE TABLE items (id INTEGER)", CancellationToken.None).ConfigureAwait(false);
        for (var index = 0; index < SegmentCount; index++)
        {
            _ = await _database.ExecuteSqlAsync("INSERT INTO items VALUES (1)", CancellationToken.None).ConfigureAwait(false);
        }

        foreach (var file in Directory.EnumerateFiles($"{path}.wal", "*.wal"))
        {
            _segments.Add(file, await File.ReadAllBytesAsync(file).ConfigureAwait(false));
        }
    }

    /// <summary>Restores the same published backlog before each measured iteration.</summary>
    [IterationSetup]
    public void RestoreSegments()
    {
        foreach (var (path, bytes) in _segments)
        {
            File.WriteAllBytes(path, bytes);
        }
    }

    /// <summary>Publishes the checkpoint and removes the entire covered backlog.</summary>
    /// <returns>Checkpoint completion.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask CheckpointAsync() => _database.CheckpointAsync(CancellationToken.None);

    /// <summary>Releases ownership and deletes benchmark data.</summary>
    /// <returns>Cleanup completion.</returns>
    [GlobalCleanup]
    public async Task CleanupAsync()
    {
        await _database.DisposeAsync().ConfigureAwait(false);
        _directory.Delete(true);
    }
}
