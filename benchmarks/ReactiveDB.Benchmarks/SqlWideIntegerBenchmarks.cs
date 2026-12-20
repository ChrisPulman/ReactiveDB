// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures SQL casts and arithmetic for wide integer types.</summary>
[System.Diagnostics.DebuggerDisplay("SQL wide integer benchmarks")]
[MemoryDiagnoser]
public class SqlWideIntegerBenchmarks
{
    /// <summary>Largest signed 128-bit integer.</summary>
    private const string SignedMaximum = "170141183460469231731687303715884105727";

    /// <summary>One below the largest signed 128-bit integer.</summary>
    private const string SignedBeforeMaximum = "170141183460469231731687303715884105726";

    /// <summary>Largest unsigned 128-bit integer.</summary>
    private const string UnsignedMaximum = "340282366920938463463374607431768211455";

    /// <summary>One below the largest unsigned 128-bit integer.</summary>
    private const string UnsignedBeforeMaximum = "340282366920938463463374607431768211454";

    /// <summary>Sixty-digit arbitrary precision input.</summary>
    private const string BigValue = "123456789012345678901234567890123456789012345678901234567890";

    /// <summary>Snapshot used by the scalar queries.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Casts the signed 128-bit maximum from SQL text.</summary>
    /// <returns>The projected row.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> HugeIntCast() =>
        Snapshot.QuerySql($"SELECT CAST('{SignedMaximum}' AS HUGEINT) AS v", CancellationToken.None).SingleAsync();

    /// <summary>Adds one at the signed 128-bit boundary.</summary>
    /// <returns>The projected row.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> HugeIntAdd() =>
        Snapshot.QuerySql($"SELECT CAST('{SignedBeforeMaximum}' AS HUGEINT) + CAST(1 AS HUGEINT) AS v", CancellationToken.None).SingleAsync();

    /// <summary>Casts the unsigned 128-bit maximum using the UHUGEINT name.</summary>
    /// <returns>The projected row.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> UHugeIntCast() =>
        Snapshot.QuerySql($"SELECT CAST('{UnsignedMaximum}' AS UHUGEINT) AS v", CancellationToken.None).SingleAsync();

    /// <summary>Adds one at the unsigned 128-bit boundary using the UINT128 alias.</summary>
    /// <returns>The projected row.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> UInt128Add() =>
        Snapshot.QuerySql($"SELECT CAST('{UnsignedBeforeMaximum}' AS UINT128) + CAST(1 AS UINT128) AS v", CancellationToken.None).SingleAsync();

    /// <summary>Casts a sixty-digit value to BIGNUM.</summary>
    /// <returns>The projected row.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> BigNumCast() =>
        Snapshot.QuerySql($"SELECT CAST('{BigValue}' AS BIGNUM) AS v", CancellationToken.None).SingleAsync();

    /// <summary>Adds one to a sixty-digit BIGNUM.</summary>
    /// <returns>The projected row.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> BigNumAdd() =>
        Snapshot.QuerySql($"SELECT CAST('{BigValue}' AS BIGNUM) + CAST(1 AS BIGNUM) AS v", CancellationToken.None).SingleAsync();
}
