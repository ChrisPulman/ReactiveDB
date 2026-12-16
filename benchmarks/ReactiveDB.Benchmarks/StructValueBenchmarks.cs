// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures struct construction and named or positional field access.</summary>
[MemoryDiagnoser]
public class StructValueBenchmarks
{
    /// <summary>Constructs a nested struct.</summary>
    /// <returns>Projected result.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Pack() => Read("SELECT struct_pack(a := 1, b := struct_pack(c := 'text')) AS result");

    /// <summary>Extracts the second field by name.</summary>
    /// <returns>Projected result.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Named() => Read("SELECT struct_extract(struct_pack(a := 1,b := 2),'b') AS result");

    /// <summary>Extracts the second field by position.</summary>
    /// <returns>Projected result.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Positional() => Read("SELECT struct_extract_at(struct_pack(a := 1,b := 2),2) AS result");

    /// <summary>Reads one result.</summary>
    /// <param name="sql">Query.</param>
    /// <returns>Projected row.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ValueTask<IReadOnlyDictionary<string, object?>> Read(string sql) => new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
}
