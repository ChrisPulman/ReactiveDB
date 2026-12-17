// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Temporal bin generation across leap years.</summary>
[MemoryDiagnoser]
public class TemporalBinsBenchmarks
{
    /// <summary>Generates exact and month-aligned boundaries.</summary>
    /// <returns>Query result.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Boundaries() =>
        new Database().Current.QuerySql(
            "SELECT equi_width_bins(DATE '2000-01-01',DATE '2024-01-01',288,true) AS m, equi_width_bins(DATE '2000-01-01',DATE '2024-01-01',288) AS d",
            CancellationToken.None).ToArrayAsync().AsTask();
}
