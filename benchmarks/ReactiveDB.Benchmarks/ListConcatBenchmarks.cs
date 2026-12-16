// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures list concatenation forms.</summary>
[MemoryDiagnoser]
public class ListConcatBenchmarks
{
    /// <summary>Combines two lists with the operator.</summary>
    /// <returns>Result rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Operator() => new Database().Current.QuerySql("SELECT range(1000) || range(1000) AS value", CancellationToken.None).ToArrayAsync().AsTask();

    /// <summary>Combines two lists with the function.</summary>
    /// <returns>Result rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Function() =>
        new Database().Current.QuerySql("SELECT list_concat(range(1000),range(1000)) AS value", CancellationToken.None).ToArrayAsync().AsTask();
}
