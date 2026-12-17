// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures elapsed-time deviations for date observations.</summary>
[MemoryDiagnoser]
public class TemporalMadBenchmarks
{
    /// <summary>Aggregates dates generated from day offsets.</summary>
    /// <returns>Query result.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Dates() =>
        new Database().Current.QuerySql("SELECT mad(make_date(i)) AS d FROM range(1024) t(i)", CancellationToken.None).SingleAsync();
}
