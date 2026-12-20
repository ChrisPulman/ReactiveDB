// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares default, constant and per-row SQL LAG offsets.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("SQL LAG offsets")]
public class SqlLagOffsetBenchmarks
{
    /// <summary>Shared input with nullable values and offsets varying from one to five.</summary>
    private const string Source = " FROM (SELECT i, CASE WHEN i % 4 = 0 THEN NULL ELSE i END AS v, (i % 5) + 1 AS d FROM range(10000) t(i)) s";

    /// <summary>Catalog for the generated input.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Uses the implicit one-row offset.</summary>
    /// <returns>The final projected row.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> DefaultOffset() => Run($"SELECT LAG(v) OVER (ORDER BY i) AS result{Source}");

    /// <summary>Uses an explicit one-row offset.</summary>
    /// <returns>The final projected row.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> ConstantOffset() => Run($"SELECT LAG(v, 1) OVER (ORDER BY i) AS result{Source}");

    /// <summary>Evaluates the offset for each input row.</summary>
    /// <returns>The final projected row.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> RowOffset() => Run($"SELECT LAG(v, d) OVER (ORDER BY i) AS result{Source}");

    /// <summary>Evaluates each offset while skipping null values.</summary>
    /// <returns>The final projected row.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> RowOffsetIgnoreNulls() => Run($"SELECT LAG(v, d IGNORE NULLS) OVER (ORDER BY i) AS result{Source}");

    /// <summary>Consumes the ordered window result for one LAG expression.</summary>
    /// <param name="sql">SQL query to evaluate.</param>
    /// <returns>The final projected row.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ValueTask<IReadOnlyDictionary<string, object?>> Run(string sql) =>
        Snapshot.QuerySql(sql, CancellationToken.None).LastAsync();
}
