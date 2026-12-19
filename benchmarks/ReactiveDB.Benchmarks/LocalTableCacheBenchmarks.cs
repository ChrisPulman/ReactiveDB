// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares repeated typed materialization with bounded immutable-array reuse.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Rows = {RowCount}")]
public class LocalTableCacheBenchmarks
{
    /// <summary>Small repeated-read input.</summary>
    private const int SmallRowCount = 128;

    /// <summary>Large repeated-read input.</summary>
    private const int LargeRowCount = 4096;

    /// <summary>Table schema.</summary>
    private static readonly TableDefinition<int, int> Definition = new("cached", static row => row);

    /// <summary>Immutable catalog.</summary>
    private DatabaseSnapshot _snapshot = null!;

    /// <summary>Warm local cache.</summary>
    private LocalTableCache<int, int> _cache = null!;

    /// <summary>Gets or sets table size.</summary>
    [Params(SmallRowCount, LargeRowCount)]
    public int RowCount { get; set; }

    /// <summary>Creates committed input and warms the cache.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task Setup()
    {
        var database = new Database();
        _ = await database.WriteAsync(
            async (transaction, token) =>
        {
            _ = await transaction.Create(Definition).InsertAsync(Enumerable.Range(0, RowCount), token);
        },
            CancellationToken.None);
        _snapshot = database.Current;
        _cache = _snapshot.WithLocalCache(Definition);
        _ = await _cache.ReadAllAsync();
    }

    /// <summary>Materializes a typed snapshot on each read.</summary>
    /// <returns>Row count.</returns>
    [Benchmark(Baseline = true)]
    public async Task<int> Uncached()
    {
        var rows = new List<int>();
        await foreach (var row in _snapshot.Open(Definition).ReadAsync())
        {
            rows.Add(row);
        }

        return rows.Count;
    }

    /// <summary>Reuses a retained immutable array.</summary>
    /// <returns>Row count.</returns>
    [Benchmark]
    public async Task<int> Cached() => (await _cache.ReadAllAsync()).Length;
}
