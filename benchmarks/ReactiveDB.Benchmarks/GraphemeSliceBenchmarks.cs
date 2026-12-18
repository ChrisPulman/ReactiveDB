// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized extended grapheme slices.</summary>
[MemoryDiagnoser]
public class GraphemeSliceBenchmarks
{
    /// <summary>Materializes left, right and substring results over joined emoji.</summary>
    /// <returns>Query results.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Slice() =>
        new Database().Current.QuerySql(
            "SELECT left_grapheme('é👩‍💻🇬🇧x', 2), right_grapheme('é👩‍💻🇬🇧x', 2), substring_grapheme('é👩‍💻🇬🇧x', 2, 2) FROM range(1000)",
            CancellationToken.None).ToArrayAsync().AsTask();
}
