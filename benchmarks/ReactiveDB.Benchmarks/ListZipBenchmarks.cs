// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures zipping lists of unequal lengths.</summary>
[MemoryDiagnoser]
public class ListZipBenchmarks
{
    /// <summary>Zips lists with null padding.</summary>
    /// <returns>Result rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Pad() =>
        new Database().Current.QuerySql("SELECT list_zip(range(1024), range(512)) AS value", CancellationToken.None).SingleAsync();

    /// <summary>Zips lists up to the shortest length.</summary>
    /// <returns>Result rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Truncate() =>
        new Database().Current.QuerySql("SELECT array_zip(range(1024), range(512), true) AS value", CancellationToken.None).SingleAsync();
}
