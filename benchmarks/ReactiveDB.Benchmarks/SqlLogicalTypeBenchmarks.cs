// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures immutable recursive type parsing.</summary>
[MemoryDiagnoser]
public class SqlLogicalTypeBenchmarks
{
    /// <summary>Parses and materializes a recursive type descriptor.</summary>
    /// <returns>Canonical type declaration.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public string ParseNested() => SqlLogicalType.Parse("STRUCT(id BIGINT, values DECIMAL(18,3)[], metadata MAP(VARCHAR, INTEGER))[8]").Name;
}
