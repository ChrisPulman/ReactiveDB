// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures month length evaluation.</summary>
[MemoryDiagnoser]
public class DaysInMonthBenchmarks
{
    /// <summary>Materializes month lengths for a date.</summary>
    /// <returns>Query rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> MonthLength() =>
        new Database().Current.QuerySql("SELECT days_in_month(DATE '2024-02-29') AS days FROM range(1000)", CancellationToken.None).ToArrayAsync().AsTask();
}
