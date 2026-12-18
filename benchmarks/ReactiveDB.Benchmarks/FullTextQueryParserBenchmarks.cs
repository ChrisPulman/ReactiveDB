// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares flat and nested search expression parsing.</summary>
[MemoryDiagnoser]
public class FullTextQueryParserBenchmarks
{
    /// <summary>Flat expression with repeated disjunction.</summary>
    private const string FlatQuery = "a OR b OR c OR d OR e OR f OR g OR h";

    /// <summary>Equivalent nested disjunction.</summary>
    private const string NestedQuery = "a OR (b OR (c OR (d OR (e OR (f OR (g OR h))))))";

    /// <summary>Parses and materializes a flat syntax tree.</summary>
    /// <returns>Materialized syntax height.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int Flat() => FullTextQueryParser.Parse(FlatQuery, CancellationToken.None).Height;

    /// <summary>Parses and materializes a nested syntax tree.</summary>
    /// <returns>Materialized syntax height.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int Nested() => FullTextQueryParser.Parse(NestedQuery, CancellationToken.None).Height;
}
