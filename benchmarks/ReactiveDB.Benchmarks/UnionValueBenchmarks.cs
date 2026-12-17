// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures tagged union construction and extraction.</summary>
[MemoryDiagnoser]
public class UnionValueBenchmarks
{
    /// <summary>Materializes extracted member values.</summary>
    /// <returns>Query rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Nested() =>
        new Database().Current.QuerySql(
            "SELECT union_extract(union_value(k := i), 'k') AS v FROM range(1000) a(i)",
            CancellationToken.None).ToArrayAsync().AsTask();
}
