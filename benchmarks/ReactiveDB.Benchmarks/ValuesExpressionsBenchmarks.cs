// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures binding and enumeration of constant VALUES expressions.</summary>
[MemoryDiagnoser]
public class ValuesExpressionsBenchmarks
{
    /// <summary>Reusable catalog for constant queries.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Reads three integer literals.</summary>
    /// <returns>Number of rows.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Literals() => Read("VALUES (7), (9), (12)");

    /// <summary>Evaluates arithmetic and parentheses.</summary>
    /// <returns>Number of rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Arithmetic() => Read("VALUES (1 + 2 * 3), ((1 + 2) * 3), ((2 + 2) * 3)");

    /// <summary>Evaluates scalar functions.</summary>
    /// <returns>Number of rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Functions() => Read("VALUES (length('1234567')), (length('123456789')), (coalesce(NULL, 12))");

    /// <summary>Evaluates searched CASE expressions.</summary>
    /// <returns>Number of rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Cases() => Read("VALUES (CASE WHEN 1 = 1 THEN 7 ELSE 0 END), (CASE WHEN 2 = 2 THEN 9 ELSE 0 END), (CASE WHEN 3 = 3 THEN 12 ELSE 0 END)");

    /// <summary>Binds and enumerates a constant query.</summary>
    /// <param name="sql">VALUES query.</param>
    /// <returns>Number of rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ValueTask<int> Read(string sql) => Snapshot.QuerySql(sql, CancellationToken.None).CountAsync();
}
