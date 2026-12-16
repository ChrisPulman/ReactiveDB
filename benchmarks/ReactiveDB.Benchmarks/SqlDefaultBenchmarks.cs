// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures batches that construct identical rows using explicit or default fields.</summary>
[System.Diagnostics.DebuggerDisplay("SQL default benchmarks")]
[MemoryDiagnoser]
public class SqlDefaultBenchmarks
{
    /// <summary>Explicit values for the input batch.</summary>
    private readonly string _explicit = Batch("7");

    /// <summary>Default quantities for the input batch.</summary>
    private readonly string _defaults = Batch("DEFAULT");

    /// <summary>Inserts a batch with a literal quantity.</summary>
    /// <returns>Commit version.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> ExplicitValues() => InsertAsync(_explicit);

    /// <summary>Inserts a batch with the default quantity.</summary>
    /// <returns>Commit version.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> DefaultValues() => InsertAsync(_defaults);

    /// <summary>Generates 100 primary keys and quantities outside the timed operation.</summary>
    /// <param name="quantity">SQL field text.</param>
    /// <returns>Batch statement.</returns>
    private static string Batch(string quantity)
    {
        const int count = 100;
        var sql = new System.Text.StringBuilder("INSERT INTO stock VALUES ");
        for (var index = 0; index < count; index++)
        {
            if (index != 0)
            {
                _ = sql.Append(',');
            }

            _ = sql.Append(System.Globalization.CultureInfo.InvariantCulture, $"({index},{quantity})");
        }

        return sql.ToString();
    }

    /// <summary>Builds and populates the destination.</summary>
    /// <param name="sql">Insert statement.</param>
    /// <returns>Commit version.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ValueTask<long> InsertAsync(string sql) =>
        new Database().WriteAsync(
            async (tx, token) =>
            {
                _ = await tx.ExecuteSqlAsync("CREATE TABLE stock (id INT PRIMARY KEY, qty INT DEFAULT 7)", token).ConfigureAwait(false);
                _ = await tx.ExecuteSqlAsync(sql, token).ConfigureAwait(false);
            },
            CancellationToken.None);
}
