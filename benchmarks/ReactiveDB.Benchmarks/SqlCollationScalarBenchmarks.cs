// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares the previous encoded implementation with scalar comparison and bounded hashing.</summary>
[MemoryDiagnoser]
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory)]
[CategoriesColumn]
[System.Diagnostics.DebuggerDisplay("{Text,nq}")]
public class SqlCollationScalarBenchmarks
{
    /// <summary>Gets or sets the workload text.</summary>
    [Params("ordinary-ascii-customer-reference-123456", "éclair\uE000😀", "\ud800tail")]
    public string Text { get; set; } = string.Empty;

    /// <summary>Measures the previous per-comparison byte arrays.</summary>
    /// <returns>Ordering result.</returns>
    [Benchmark(Baseline = true)]
    [BenchmarkCategory("Compare")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int EncodedCompare() => Encoding.UTF8.GetBytes(Text).AsSpan().SequenceCompareTo(Encoding.UTF8.GetBytes(Text));

    /// <summary>Measures comparison without encoded arrays.</summary>
    /// <returns>Ordering result.</returns>
    [Benchmark]
    [BenchmarkCategory("Compare")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int ScalarCompare() => SqlCollation.Binary.Compare(Text, Text);

    /// <summary>Measures the previous encoded hash allocation.</summary>
    /// <returns>Hash result.</returns>
    [Benchmark(Baseline = true)]
    [BenchmarkCategory("Hash")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int EncodedHash()
    {
        HashCode hash = default;
        hash.AddBytes(Encoding.UTF8.GetBytes(Text));
        return hash.ToHashCode();
    }

    /// <summary>Measures hashing without encoded arrays.</summary>
    /// <returns>Hash result.</returns>
    [Benchmark]
    [BenchmarkCategory("Hash")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int BufferedHash() => SqlCollation.Binary.GetHashCode(Text);
}
