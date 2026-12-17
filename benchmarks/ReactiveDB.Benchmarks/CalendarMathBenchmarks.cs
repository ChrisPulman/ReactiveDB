// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures calendar-aware interval arithmetic in SQL.</summary>
[MemoryDiagnoser]
public class CalendarMathBenchmarks
{
    /// <summary>Reusable catalog.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Shifts a timestamp by mixed calendar and elapsed components.</summary>
    /// <returns>Number of projected rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> TimestampInterval() =>
        Snapshot.QuerySql("SELECT TIMESTAMP '2024-01-31 23:00:00' + INTERVAL '1 month 1 day 2 hours' FROM range(1024) t(i)", CancellationToken.None).CountAsync();
}
