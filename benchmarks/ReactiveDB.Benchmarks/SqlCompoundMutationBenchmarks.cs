// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares compound equality mutations with general predicate scans.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Compound SQL mutations")]
public class SqlCompoundMutationBenchmarks
{
    /// <summary>Number of rows in each input.</summary>
    private const int RowCount = 512;

    /// <summary>Each first key occurs in 64 rows.</summary>
    private const int GroupCount = 8;

    /// <summary>Update sharing the two-component match predicate.</summary>
    private const string Update = "UPDATE items AS t SET amount = s.delta FROM changes AS s WHERE t.group_id = s.group_id AND t.id = s.id";

    /// <summary>Merge sharing the two-component match predicate.</summary>
    private const string Merge = "MERGE INTO items AS t USING changes AS s ON t.group_id = s.group_id AND t.id = s.id";

    /// <summary>The action shared by both merge predicates.</summary>
    private const string MergeAction = " WHEN MATCHED THEN UPDATE SET amount = s.delta";

    /// <summary>Database reused by the benchmark operations.</summary>
    private readonly Database _database = new();

    /// <summary>Creates the inputs and checks all four operations outside measurement.</summary>
    /// <returns>The setup task.</returns>
    /// <exception cref="InvalidOperationException">A mutation produced an unexpected count or value.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        var token = CancellationToken.None;
        _ = await _database.ExecuteSqlAsync("CREATE TABLE items (group_id BIGINT, id BIGINT, amount BIGINT)", token).ConfigureAwait(false);
        _ = await _database.ExecuteSqlAsync("CREATE TABLE changes (group_id BIGINT, id BIGINT, delta BIGINT)", token).ConfigureAwait(false);
        _ = await _database.ExecuteSqlAsync($"INSERT INTO items SELECT i % {GroupCount}, i, -1 FROM range({RowCount}) t(i)", token).ConfigureAwait(false);
        _ = await _database.ExecuteSqlAsync($"INSERT INTO changes SELECT i % {GroupCount}, i, i + 1 FROM range({RowCount}) t(i)", token).ConfigureAwait(false);

        await VerifyAsync(UpdateEquality).ConfigureAwait(false);
        await VerifyAsync(UpdateScan).ConfigureAwait(false);
        await VerifyAsync(MergeEquality).ConfigureAwait(false);
        await VerifyAsync(MergeScan).ConfigureAwait(false);
    }

    /// <summary>Updates rows using the compound equality predicate.</summary>
    /// <returns>The number of updated rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> UpdateEquality() => _database.ExecuteSqlAsync(Update, CancellationToken.None);

    /// <summary>Updates the same rows using general predicate evaluation.</summary>
    /// <returns>The number of updated rows.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> UpdateScan() => _database.ExecuteSqlAsync($"{Update} AND s.id >= 0", CancellationToken.None);

    /// <summary>Merges rows using the compound equality predicate.</summary>
    /// <returns>The number of updated rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> MergeEquality() => _database.ExecuteSqlAsync($"{Merge}{MergeAction}", CancellationToken.None);

    /// <summary>Merges the same rows using general predicate evaluation.</summary>
    /// <returns>The number of updated rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> MergeScan() => _database.ExecuteSqlAsync($"{Merge} AND s.id >= 0{MergeAction}", CancellationToken.None);

    /// <summary>Checks the mutation count and every resulting value after resetting the target.</summary>
    /// <param name="mutation">The mutation to verify.</param>
    /// <returns>The verification task.</returns>
    /// <exception cref="InvalidOperationException">The mutation produced an incorrect count or value.</exception>
    private async Task VerifyAsync(Func<ValueTask<long>> mutation)
    {
        var token = CancellationToken.None;
        _ = await _database.ExecuteSqlAsync("UPDATE items SET amount = -1", token).ConfigureAwait(false);
        var count = await mutation().ConfigureAwait(false);
        var incorrect = await _database.Current.QuerySql("SELECT id FROM items WHERE amount <> id + 1", token).ToArrayAsync(token).ConfigureAwait(false);
        if (count != RowCount || incorrect.Length != 0)
        {
            throw new InvalidOperationException($"Expected {RowCount} updated rows and no incorrect values; got {count} updates and {incorrect.Length} incorrect values.");
        }
    }
}
