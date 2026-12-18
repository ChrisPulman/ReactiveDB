// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized source position projection.</summary>
[MemoryDiagnoser]
public class OrdinalityBenchmarks
{
    /// <summary>Series catalog.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Materializes filtered source positions.</summary>
    /// <returns>Projected rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Positions() =>
        Snapshot.QuerySql("SELECT ordinality FROM range(1000) WITH ORDINALITY WHERE range > 500", CancellationToken.None).ToArrayAsync();
}
