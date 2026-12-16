// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures nested lexical references.</summary>
[MemoryDiagnoser]
public class OuterLevelsBenchmarks
{
    /// <summary>Evaluates nested scalar references over input rows.</summary>
    /// <returns>Result rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Nested() =>
        new Database().Current.QuerySql("SELECT (SELECT (SELECT i)) AS v FROM range(1000) t(i)", CancellationToken.None).ToArrayAsync().AsTask();
}
