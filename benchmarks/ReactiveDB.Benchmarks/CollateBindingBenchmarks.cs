// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures explicit collation binding and text comparison.</summary>
[MemoryDiagnoser]
public class CollateBindingBenchmarks
{
    /// <summary>Materializes comparison results for composed text policies.</summary>
    /// <returns>Result rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Compare() =>
        new Database().Current.QuerySql("SELECT 'É' COLLATE nocase.noaccent = 'e' AS value FROM range(1000)", CancellationToken.None).ToArrayAsync().AsTask();
}
