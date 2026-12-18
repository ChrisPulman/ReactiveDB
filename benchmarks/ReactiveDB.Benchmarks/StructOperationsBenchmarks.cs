// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures ordered struct inspection.</summary>
[MemoryDiagnoser]
public class StructOperationsBenchmarks
{
    /// <summary>Reads typed values.</summary>
    /// <returns>Projected result.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Values() => Read("SELECT struct_values(struct_pack(a := 1, b := 2)) AS result");

    /// <summary>Reads ordered keys.</summary>
    /// <returns>Projected result.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Keys() => Read("SELECT struct_keys(struct_pack(a := 1)) AS result");

    /// <summary>Finds a value position.</summary>
    /// <returns>Projected result.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Position() => Read("SELECT struct_position(struct_pack(a := 1, b := 3), 3) AS result");

    /// <summary>Reads one result.</summary>
    /// <param name="sql">Query.</param>
    /// <returns>Projected row.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ValueTask<IReadOnlyDictionary<string, object?>> Read(string sql) => new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
}
