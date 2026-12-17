// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures bound interval unit conversion.</summary>
[MemoryDiagnoser]
public class IntervalUnitBenchmarks
{
    /// <summary>Constructs elapsed intervals from row quantities.</summary>
    /// <returns>Result count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Dynamic() => new Database().Current.QuerySql(
        "SELECT INTERVAL (i+1) HOUR AS v FROM range(1024) t(i)",
        CancellationToken.None).CountAsync();
}
