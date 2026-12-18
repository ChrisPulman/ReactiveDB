// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures durable publication with default disabled metrics.</summary>
[MemoryDiagnoser]
public class PersistenceMetricsBenchmarks
{
    /// <summary>Commits and checkpoints an empty durable catalog.</summary>
    /// <returns>Committed version.</returns>
    [Benchmark]
    public async Task<long> CommitAndCheckpoint()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(directory);
        try
        {
            await using var database = await DatabaseFile.OpenAsync(Path.Combine(directory, "catalog.dbrx"), new(), CancellationToken.None);
            var version = await database.WriteAsync(static (_, _) => ValueTask.CompletedTask, CancellationToken.None);
            await database.CheckpointAsync(CancellationToken.None);
            return version;
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }
}
