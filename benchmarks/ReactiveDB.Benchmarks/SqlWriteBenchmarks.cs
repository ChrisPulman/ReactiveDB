// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures transactional SQL row binding for 1,000 two-column rows.</summary>
[MemoryDiagnoser]
public class SqlWriteBenchmarks
{
    /// <summary>Schema used for each independent transaction.</summary>
    private static readonly TableDefinition<long, (long Id, long Amount)> Sales =
        new TableDefinition<long, (long Id, long Amount)>("sales", static row => row.Id)
            .WithKeyColumn("id", static row => row.Id)
            .WithColumn("amount", static row => row.Amount)
            .WithRowFactory(static row => ((long)row["id"]!, (long)row["amount"]!));

    /// <summary>Inserts a query whose names match the target.</summary>
    /// <returns>Published version.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Aligned() => RunAsync(false, false);

    /// <summary>Maps source names by position.</summary>
    /// <returns>Published version.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Positional() => RunAsync(true, false);

    /// <summary>Applies an arithmetic update after the aligned insert.</summary>
    /// <returns>Published version.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> InsertAndUpdate() => RunAsync(false, true);

    /// <summary>Combines two batches of 1,000 matching primary keys.</summary>
    /// <returns>Published version.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> ConflictUpdate() =>
        new Database().WriteAsync(
            static async (tx, token) =>
            {
                _ = tx.Create(Sales);
                const string insert = "INSERT INTO sales SELECT i AS id, i + 1 AS amount FROM range(1000) t(i)";
                _ = await tx.ExecuteSqlAsync(insert, token).ConfigureAwait(false);
                _ = await tx.ExecuteSqlAsync($"{insert} ON CONFLICT (id) DO UPDATE SET amount = amount + excluded.amount", token).ConfigureAwait(false);
            },
            CancellationToken.None);

    /// <summary>Returns 1,000 inserted rows and reads a named field from each result.</summary>
    /// <returns>Published version.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> ReturningBatch() =>
        new Database().WriteAsync(
            static async (tx, token) =>
            {
                _ = tx.Create(Sales);
                const string sql = "INSERT INTO sales SELECT i AS id, i + 1 AS amount FROM range(1000) t(i) RETURNING *";
                var rows = await tx.ExecuteReturningAsync(sql, token).ConfigureAwait(false);
                long sum = 0;
                for (var index = 0; index < rows.Count; index++)
                {
                    sum += (long)rows[index]["amount"]!;
                }

                const long expected = 500_500L;
                if (sum != expected)
                {
                    throw new InvalidOperationException("Unexpected total.");
                }
            },
            CancellationToken.None);

    /// <summary>Creates a fresh catalog and runs the requested operations.</summary>
    /// <param name="positional">Map differently named columns.</param>
    /// <param name="update">Also evaluate a SET expression.</param>
    /// <returns>Published version.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ValueTask<long> RunAsync(bool positional, bool update) =>
        new Database().WriteAsync(
            async (tx, token) =>
            {
                _ = tx.Create(Sales);
                var sql = positional
                    ? "INSERT INTO sales SELECT i, i + 1 AS total FROM range(1000) t(i)"
                    : "INSERT INTO sales SELECT i AS id, i + 1 AS amount FROM range(1000) t(i)";
                _ = await tx.ExecuteSqlAsync(sql, token).ConfigureAwait(false);
                if (update)
                {
                    _ = await tx.ExecuteSqlAsync("UPDATE sales SET amount = amount + 1", token).ConfigureAwait(false);
                }
            },
            CancellationToken.None);
}
