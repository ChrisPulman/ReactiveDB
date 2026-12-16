// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures projection binding and repeated reads over the same typed input.</summary>
[System.Diagnostics.DebuggerDisplay("Rows = {Rows}")]
[MemoryDiagnoser]
public class ColumnSelectionBenchmarks
{
    /// <summary>Source schema shared by all selectors.</summary>
    private static readonly IReadOnlyDictionary<string, Func<int, object?>> Columns = new Dictionary<string, Func<int, object?>>
    {
        ["id"] = static n => n,
        ["metric_a"] = static n => n,
        ["metric_b"] = static n => n + 1,
        ["metric_c"] = static n => n - 1,
    };

    /// <summary>Gets or sets the row count.</summary>
    [Params(1, 4096)]
    public int Rows { get; set; }

    /// <summary>Binds each column explicitly.</summary>
    /// <returns>Projected count.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Explicit() => Read("SELECT metric_a, metric_b, metric_c FROM data");

    /// <summary>Removes the identifier.</summary>
    /// <returns>Projected count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Exclude() => Read("SELECT * EXCLUDE id FROM data");

    /// <summary>Selects by a pattern.</summary>
    /// <returns>Projected count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Pattern() => Read("SELECT COLUMNS('^metric_') FROM data");

    /// <summary>Executes a fresh plan over the requested number of records.</summary>
    /// <param name="sql">Projection.</param>
    /// <returns>Output count.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ValueTask<int> Read(string sql) => Enumerable.Range(0, Rows).ToAsyncEnumerable().QuerySql(sql, Columns, CancellationToken.None).CountAsync();
}
