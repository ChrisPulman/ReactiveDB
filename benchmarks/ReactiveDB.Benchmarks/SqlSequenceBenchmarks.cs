// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares explicit and sequence-generated keys for identical stored data.</summary>
[System.Diagnostics.DebuggerDisplay("SQL sequence benchmarks")]
[MemoryDiagnoser]
public class SqlSequenceBenchmarks
{
    /// <summary>Inserts a thousand rows with explicit keys.</summary>
    /// <returns>Commit version.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> ExplicitKeys() => InsertAsync("INSERT INTO items SELECT i AS id, i AS payload FROM range(1,1001) t(i)");

    /// <summary>Inserts a thousand rows with generated keys.</summary>
    /// <returns>Commit version.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> GeneratedKeys() => InsertAsync("INSERT INTO items (payload) SELECT i FROM range(1,1001) t(i)");

    /// <summary>Generates keys in the source projection.</summary>
    /// <returns>Commit version.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> ProjectedKeys() => InsertAsync("INSERT INTO items SELECT nextval('ids') AS id, i AS payload FROM range(1,1001) t(i)");

    /// <summary>Runs a batch against a fresh catalog.</summary>
    /// <param name="sql">Batch insertion.</param>
    /// <returns>Commit version.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ValueTask<long> InsertAsync(string sql) =>
        new Database().WriteAsync(
            async (tx, token) =>
            {
                _ = await tx.ExecuteSqlAsync("CREATE SEQUENCE ids", token).ConfigureAwait(false);
                _ = await tx.ExecuteSqlAsync("CREATE TABLE items (id BIGINT PRIMARY KEY DEFAULT nextval('ids'), payload BIGINT)", token).ConfigureAwait(false);
                _ = await tx.ExecuteSqlAsync(sql, token).ConfigureAwait(false);
            },
            CancellationToken.None);
}
