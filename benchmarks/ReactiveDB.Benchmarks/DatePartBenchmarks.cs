// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Calendar aggregation over timestamp rows.</summary>
[MemoryDiagnoser]
public class DatePartBenchmarks
{
    /// <summary>Timestamp input.</summary>
    private static readonly IAsyncEnumerable<DateTime> Rows = CreateRows();

    /// <summary>Timestamp column.</summary>
    private static readonly Dictionary<string, Func<DateTime, object?>> Columns = new() { ["v"] = static v => v };

    /// <summary>Aggregates extracted month fields.</summary>
    /// <returns>Aggregate row.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Extract() => Rows.QuerySql("SELECT SUM(date_part('month',v)) AS total FROM inputs", Columns).SingleAsync();

    /// <summary>Groups timestamps by calendar month.</summary>
    /// <returns>Number of groups.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Truncate() => Rows.QuerySql("SELECT date_trunc('month',v) AS month, COUNT(*) AS total FROM inputs GROUP BY date_trunc('month',v)", Columns).CountAsync();

    /// <summary>Creates repeatable timestamp rows.</summary>
    /// <returns>Timestamp stream.</returns>
    private static IAsyncEnumerable<DateTime> CreateRows()
    {
        var rows = new DateTime[10_000];
        var start = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        for (var index = 0; index < rows.Length; index++)
        {
            rows[index] = start.AddHours(index);
        }

        return rows.ToAsyncEnumerable();
    }
}
