// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures integer materialization and stepped list slicing.</summary>
[MemoryDiagnoser]
public class ListSliceBenchmarks
{
    /// <summary>Builds a thousand integer values.</summary>
    /// <returns>Result rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Range() => new Database().Current.QuerySql("SELECT range(1000) AS value", CancellationToken.None).ToArrayAsync().AsTask();

    /// <summary>Builds and slices every other integer.</summary>
    /// <returns>Result rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Slice() => new Database().Current.QuerySql("SELECT list_slice(range(1000),1,1000,2) AS value", CancellationToken.None).ToArrayAsync().AsTask();
}
