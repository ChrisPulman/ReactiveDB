// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures Unicode text similarity functions.</summary>
[MemoryDiagnoser]
public class TextSimilarityBenchmarks
{
    /// <summary>Computes three metrics across a thousand rows.</summary>
    /// <returns>Inserted count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Similarity() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT jaro_similarity('martha','marhta') AS j, jaro_winkler_similarity('martha','marhta') AS w, "
        + "jaccard('martha','marhta') AS overlap FROM range(1024) r(i)",
        CancellationToken.None);
}
