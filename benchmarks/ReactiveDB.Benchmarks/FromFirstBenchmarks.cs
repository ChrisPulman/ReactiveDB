// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares equivalent SELECT-first and FROM-first queries over mapped streams.</summary>
[MemoryDiagnoser]
public class FromFirstBenchmarks
{
    /// <summary>Row count for each run.</summary>
    private const int Size = 1_024;

    /// <summary>Period of the generated amounts.</summary>
    private const int Period = 100;

    /// <summary>Maps the source values to query columns.</summary>
    private static readonly Dictionary<string, Func<int, object?>> Columns = new() { ["id"] = static value => value, ["amount"] = static value => value % Period };

    /// <summary>Filters and projects a stream using SELECT-first syntax.</summary>
    /// <returns>The projected rows.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> SelectFirst() =>
        Read("SELECT id, amount * 2 AS doubled FROM data WHERE amount >= 50 AND id < 900");

    /// <summary>Filters and projects the same stream using FROM-first syntax.</summary>
    /// <returns>The projected rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> FromFirst() =>
        Read("FROM data SELECT id, amount * 2 AS doubled WHERE amount >= 50 AND id < 900");

    /// <summary>Executes and materializes a mapped stream query.</summary>
    /// <param name="sql">The query to execute.</param>
    /// <returns>The projected rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ValueTask<IReadOnlyDictionary<string, object?>[]> Read(string sql) =>
        Enumerable.Range(0, Size).ToAsyncEnumerable().QuerySql(sql, Columns, CancellationToken.None).ToArrayAsync();
}
