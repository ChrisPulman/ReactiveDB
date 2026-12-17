// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialization of a physical page.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Physical column page")]
public class ParquetPagesBenchmarks
{
    /// <summary>Materializes a wire page.</summary>
    /// <returns>Decoded physical values.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public object?[] Decode() =>
        ParquetPages.Decode(Convert.FromHexString("1500150815082C150215001506150600002A000000"), "INT32", 0, false, 0, 1, default);
}
