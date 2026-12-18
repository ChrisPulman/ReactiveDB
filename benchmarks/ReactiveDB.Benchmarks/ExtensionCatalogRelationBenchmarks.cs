// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures querying captured extension metadata.</summary>
[System.Diagnostics.DebuggerDisplay("Extension catalog relation benchmarks")]
[MemoryDiagnoser]
public class ExtensionCatalogRelationBenchmarks
{
    /// <summary>Captured sanitized source.</summary>
    private readonly ISqlSource _source = new SqlExtensionCatalog([new("sample", "1.0.0", true, true, true, [], [], "1.0.0", "2.0.0", ExtensionCatalogFailure.None)]);

    /// <summary>Materializes projected installed extensions.</summary>
    /// <returns>Materialized result rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Query() =>
        CatalogQuery.Execute("SELECT extension_name FROM information_schema.extensions WHERE installed = TRUE", new(_ => _source, 0), CancellationToken.None).Rows.ToArrayAsync();
}
