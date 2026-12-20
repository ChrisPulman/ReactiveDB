// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures comment normalization across SQL literal forms.</summary>
[MemoryDiagnoser]
public class SqlLiteralBenchmarks
{
    /// <summary>Normalizes an ordinary statement without comments.</summary>
    /// <returns>Normalized SQL.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public string Ordinary() => SqlComments.Normalize("SELECT id, 'ordinary text' AS value FROM items WHERE id = 42");

    /// <summary>Normalizes a tagged dollar literal containing comment markers.</summary>
    /// <returns>Normalized SQL.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public string DollarTagged() => SqlComments.Normalize("SELECT $tag$literal /* marker */ -- text\nnext$tag$ AS value");

    /// <summary>Normalizes an escape literal containing an escaped quote and comment markers.</summary>
    /// <returns>Normalized SQL.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public string EscapeLiteral() => SqlComments.Normalize("SELECT E'escaped \\' quote /* marker */ -- text' AS value");

    /// <summary>Normalizes nested and line comments around both literal forms.</summary>
    /// <returns>Normalized SQL.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public string MixedComments() => SqlComments.Normalize("/* outer /* inner */ end */ SELECT $tag$-- text$tag$, E'escaped \\' quote' -- tail\n");
}
