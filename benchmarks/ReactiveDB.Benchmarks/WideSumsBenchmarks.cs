// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures wide numeric accumulation.</summary>
[MemoryDiagnoser]
public class WideSumsBenchmarks
{
    /// <summary>Accumulates wide values across a thousand rows.</summary>
    /// <returns>Result row.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Sum() => new Database().Current.QuerySql(
        "SELECT SUM(i::HUGEINT) AS s, AVG(i::HUGEINT) AS a FROM range(1024) r(i)",
        CancellationToken.None).SingleAsync();
}
