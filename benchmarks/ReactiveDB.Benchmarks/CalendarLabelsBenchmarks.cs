// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures calendar labels and month-end calculations.</summary>
[MemoryDiagnoser]
public class CalendarLabelsBenchmarks
{
    /// <summary>Reads weekday and month names.</summary>
    /// <returns>Query rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Names() =>
        new Database().Current.QuerySql("SELECT dayname(DATE '2024-02-29') AS d, monthname(DATE '2024-02-29') AS m FROM range(1000)", CancellationToken.None).ToArrayAsync().AsTask();

    /// <summary>Finds the last date of the month.</summary>
    /// <returns>Query rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> LastDay() =>
        new Database().Current.QuerySql("SELECT last_day(DATE '2024-02-01') AS d FROM range(1000)", CancellationToken.None).ToArrayAsync().AsTask();
}
