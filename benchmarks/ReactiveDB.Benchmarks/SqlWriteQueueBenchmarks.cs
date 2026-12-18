// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares equal fresh-database write batches including queue lifetime.</summary>
[MemoryDiagnoser]
public class SqlWriteQueueBenchmarks
{
    /// <summary>Executes a direct serial batch.</summary>
    /// <returns>Total affected rows.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<long> Direct() => BatchAsync(new Database());

    /// <summary>Executes the same batch through a bounded queue.</summary>
    /// <returns>Total affected rows.</returns>
    [Benchmark]
    public async Task<long> Queued()
    {
        await using var queue = new SqlWriteQueue(new Database(), 1);
        return await BatchAsync(queue);
    }

    /// <summary>Materializes the same statements for either executor.</summary>
    /// <param name="executor">Write target.</param>
    /// <returns>Total affected rows.</returns>
    private static async Task<long> BatchAsync(ISqlExecutor executor)
    {
        const int count = 32;
        var affected = await executor.ExecuteSqlAsync("CREATE TABLE item AS SELECT 0 AS n", CancellationToken.None);
        for (var index = 0; index < count; index++)
        {
            affected += await executor.ExecuteSqlAsync("UPDATE item SET n = n + 1", CancellationToken.None);
        }

        return affected;
    }
}
