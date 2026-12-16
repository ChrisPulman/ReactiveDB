// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures binding and enumeration of constant VALUES rows with casts.</summary>
[MemoryDiagnoser]
public class ValuesCastBenchmarks
{
    /// <summary>Reusable catalog for constant queries.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Reads three integer literals.</summary>
    /// <returns>Number of rows.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Literals() => Read("VALUES (42), (7), (15)");

    /// <summary>Converts three text constants using CAST.</summary>
    /// <returns>Number of rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Cast() => Read("VALUES (CAST('42' AS INTEGER)), (CAST('7' AS INTEGER)), (CAST('15' AS INTEGER))");

    /// <summary>Converts text constants, including a failed TRY_CAST.</summary>
    /// <returns>Number of rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> TryCast() => Read("VALUES (TRY_CAST('42' AS INTEGER)), (TRY_CAST('bad' AS INTEGER)), (TRY_CAST('15' AS INTEGER))");

    /// <summary>Converts three text constants using postfix casts.</summary>
    /// <returns>Number of rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> PostfixCast() => Read("VALUES ('42'::INTEGER), ('7'::INTEGER), ('15'::INTEGER)");

    /// <summary>Binds and enumerates a constant query.</summary>
    /// <param name="sql">VALUES query.</param>
    /// <returns>Number of rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ValueTask<int> Read(string sql) => Snapshot.QuerySql(sql, CancellationToken.None).CountAsync();
}
