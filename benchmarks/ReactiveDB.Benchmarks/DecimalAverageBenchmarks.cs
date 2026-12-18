// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures exact decimal averaging over generated values.</summary>
[MemoryDiagnoser]
public class DecimalAverageBenchmarks
{
    /// <summary>Materializes the average result.</summary>
    /// <returns>Completed aggregate row.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Average() => new Database().Current.QuerySql(
        "SELECT decimal_average(i::DECIMAL(18,2)) AS v FROM range(10000) t(i)",
        CancellationToken.None).SingleAsync();
}
