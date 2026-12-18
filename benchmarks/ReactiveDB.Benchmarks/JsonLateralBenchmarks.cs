// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialization of dependent document traversals.</summary>
[MemoryDiagnoser]
public class JsonLateralBenchmarks
{
    /// <summary>Traverses separate documents for successive outer rows.</summary>
    /// <returns>Materialized dependent values.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Documents() =>
        new Database().Current.QuerySql(
            "SELECT e.n,j.value,j.json,j.root,j.rowid FROM (VALUES (1,'[10,11]'),(2,'[20,21]')) e(n,doc), json_each(e.doc) j",
            CancellationToken.None).ToArrayAsync();
}
