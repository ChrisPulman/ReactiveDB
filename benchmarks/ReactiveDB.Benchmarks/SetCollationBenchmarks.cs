// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures collation-aware set hashing and positional or label binding.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("{Operation,nq} COLLATE {Policy,nq}")]
public class SetCollationBenchmarks
{
    /// <summary>Gets or sets the alignment and multiplicity mode.</summary>
    [Params("UNION", "UNION ALL", "UNION BY NAME", "INTERSECT ALL", "EXCEPT ALL")]
    public string Operation { get; set; } = "UNION";

    /// <summary>Gets or sets the comparison policy.</summary>
    [Params("binary", "nocase.noaccent")]
    public string Policy { get; set; } = "binary";

    /// <summary>Consumes duplicate-heavy text streams with an aligned numeric key.</summary>
    /// <returns>Materialized rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Combine() => new Database().Current.QuerySql(
        $"SELECT 'É' COLLATE {Policy} AS v, range % 10 AS n FROM range(1000) {Operation} SELECT 'e' COLLATE {Policy} AS v, range % 10 AS n FROM range(1000)",
        CancellationToken.None).ToArrayAsync().AsTask();
}
