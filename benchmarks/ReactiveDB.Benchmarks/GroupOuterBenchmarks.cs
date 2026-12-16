// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures grouped subqueries with outer values.</summary>
[MemoryDiagnoser]
public class GroupOuterBenchmarks
{
    /// <summary>Evaluates a correlated grouped expression per input row.</summary>
    /// <returns>Query rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Projection() =>
        new Database().Current.QuerySql("SELECT (SELECT SUM(j)+i FROM range(4) b(j)) AS v FROM range(1000) a(i)", CancellationToken.None).ToArrayAsync().AsTask();
}
