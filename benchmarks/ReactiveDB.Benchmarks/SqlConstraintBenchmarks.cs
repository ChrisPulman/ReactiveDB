// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures unique index maintenance on 1,000 checked rows.</summary>
[System.Diagnostics.DebuggerDisplay("SQL constraint benchmarks")]
[MemoryDiagnoser]
public class SqlConstraintBenchmarks
{
    /// <summary>Unique values and a check on the stored amount.</summary>
    private const string Create = "CREATE TABLE sales (id BIGINT PRIMARY KEY, code BIGINT UNIQUE, amount BIGINT CHECK (amount >= 0))";

    /// <summary>One thousand indexed rows.</summary>
    private const string Insert = "INSERT INTO sales SELECT i AS id, i + 1 AS code, i AS amount FROM range(1000) t(i)";

    /// <summary>Reusable conflict update destination.</summary>
    private readonly Database _database = new();

    /// <summary>Populates the persistent conflict destination.</summary>
    /// <returns>Setup task.</returns>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _ = await _database.ExecuteSqlAsync(Create, CancellationToken.None).ConfigureAwait(false);
        _ = await _database.ExecuteSqlAsync(Insert, CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>Creates a constrained index and inserts the full batch.</summary>
    /// <returns>Committed version.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> InsertBatch() =>
        new Database().WriteAsync(
            static async (tx, token) =>
            {
                _ = await tx.ExecuteSqlAsync(Create, token).ConfigureAwait(false);
                _ = await tx.ExecuteSqlAsync(Insert, token).ConfigureAwait(false);
            },
            CancellationToken.None);

    /// <summary>Resolves one owner and updates a non-key field.</summary>
    /// <returns>Affected row count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> ConflictUpdate() =>
        _database.ExecuteSqlAsync("INSERT INTO sales VALUES (1000, 500, 1) ON CONFLICT(code) DO UPDATE SET amount = amount + excluded.amount", CancellationToken.None);
}
