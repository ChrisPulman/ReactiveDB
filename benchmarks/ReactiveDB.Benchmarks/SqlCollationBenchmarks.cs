// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures native collation key comparison.</summary>
[MemoryDiagnoser]
public class SqlCollationBenchmarks
{
    /// <summary>Compares canonically equivalent case variants.</summary>
    /// <returns>Ordering result.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int Compare() => SqlCollation.Parse("nocase.nfc").Compare("Éclair", "e\u0301CLAIR");
}
