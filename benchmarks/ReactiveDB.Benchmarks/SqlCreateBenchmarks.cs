// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures SQL table creation and population from 1,000 two-column rows.</summary>
[MemoryDiagnoser]
public class SqlCreateBenchmarks
{
    /// <summary>Input for both cases.</summary>
    private const string Source = "SELECT i AS id, i + 1 AS amount FROM range(1000) t(i)";

    /// <summary>Infers a schema from a query.</summary>
    /// <returns>Copied row count.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> FromQuery() => new Database().ExecuteSqlAsync($"CREATE TABLE sales AS {Source}", CancellationToken.None);

    /// <summary>Creates an explicit primary key then inserts the same query in the same transaction.</summary>
    /// <returns>Committed version.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> WithPrimaryKey() =>
        new Database().WriteAsync(
            static async (tx, token) =>
            {
                _ = await tx.ExecuteSqlAsync("CREATE TABLE sales (id BIGINT PRIMARY KEY, amount BIGINT)", token).ConfigureAwait(false);
                _ = await tx.ExecuteSqlAsync($"INSERT INTO sales {Source}", token).ConfigureAwait(false);
            },
            CancellationToken.None);
}
