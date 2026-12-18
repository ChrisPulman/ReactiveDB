// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized target directed remapping.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("{_sql}")]
public class StructRemapBenchmarks
{
    /// <summary>Runtime generated input query.</summary>
    private string _sql = string.Empty;

    /// <summary>Creates runtime input.</summary>
    [GlobalSetup]
    public void Setup() => _sql = string.Create(
        System.Globalization.CultureInfo.InvariantCulture,
        $"SELECT remap_struct(struct_pack(a := {Environment.TickCount}), CAST(NULL AS STRUCT(b BIGINT)), struct_pack(b := 'a'), NULL) AS result");

    /// <summary>Materializes the remapped record.</summary>
    /// <returns>Projected result.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Remap() => new Database().Current.QuerySql(_sql, CancellationToken.None).SingleAsync();
}
