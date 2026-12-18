// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures scoped histogram table execution.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Histogram table benchmark")]
public class HistogramTableBenchmarks
{
    /// <summary>Reusable query catalog.</summary>
    private readonly DatabaseSnapshot _snapshot = new Database().Current;

    /// <summary>Materializes histogram bins over generated observations.</summary>
    /// <returns>Histogram rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Values() => _snapshot.QuerySql(
        "WITH t AS (SELECT i FROM range(10000) r(i)) SELECT * FROM histogram_values(t,i,20,'equi-width')",
        CancellationToken.None).ToArrayAsync();
}
