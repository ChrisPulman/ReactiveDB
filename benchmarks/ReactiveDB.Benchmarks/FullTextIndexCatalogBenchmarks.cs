// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures retained immutable index reads.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Count = {_catalog.Count}")]
public class FullTextIndexCatalogBenchmarks
{
    /// <summary>Retained catalog.</summary>
    private readonly FullTextIndexCatalog<string> _catalog = new FullTextIndexCatalog<string>().Create("docs", new Database().Current, "v1", static _ => "materialized index");

    /// <summary>Reads the retained payload.</summary>
    /// <returns>Materialized payload.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public string Read() => _catalog.Get("docs").Payload;
}
