// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures immutable struct field edits.</summary>
[MemoryDiagnoser]
public class StructEditBenchmarks
{
    /// <summary>Updates a field.</summary>
    /// <returns>Projected result.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Update() => Read("SELECT struct_update(struct_pack(a := 1, b := 2), b := 3) AS result");

    /// <summary>Adds a field.</summary>
    /// <returns>Projected result.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Insert() => Read("SELECT struct_insert(struct_pack(a := 1), b := 3) AS result");

    /// <summary>Combines two structs.</summary>
    /// <returns>Projected result.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Concat() => Read("SELECT struct_concat(struct_pack(a := 1), struct_pack(b := 3)) AS result");

    /// <summary>Reads one result.</summary>
    /// <param name="sql">Query.</param>
    /// <returns>Projected row.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ValueTask<IReadOnlyDictionary<string, object?>> Read(string sql) => new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
}
