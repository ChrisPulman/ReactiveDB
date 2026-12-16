// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures correlated window expressions.</summary>
[MemoryDiagnoser]
public class WindowOuterBenchmarks
{
    /// <summary>Evaluates one window for each outer row.</summary>
    /// <returns>Query rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Nested() =>
        new Database().Current.QuerySql(
            "SELECT (SELECT SUM(i+j) OVER (ORDER BY i+j) FROM range(1) b(j)) AS v FROM range(1000) a(i)",
            CancellationToken.None).ToArrayAsync().AsTask();
}
