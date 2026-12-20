// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares row-at-a-time publication with typed batched migration over identical SQLite bytes.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("SQLite migration")]
public class SqliteMigrationBenchmarks
{
    /// <summary>Source rows.</summary>
    private const int RowCount = 71;

    /// <summary>Physical source columns.</summary>
    private const int PhysicalColumns = 6;

    /// <summary>Transfer batch size.</summary>
    private const int BatchRows = 16;

    /// <summary>Key-only target keeps destination work identical between paths.</summary>
    private static readonly TableDefinition<long, long> Definition = new("readings", static row => row);

    /// <summary>Measures a separate transaction and publication per row.</summary>
    /// <returns>Committed row count.</returns>
    [Benchmark(Baseline = true)]
    public async Task<long> RowAtATime()
    {
        await using var stream = new MemoryStream(Tests.SqliteFixtureData.Utf8());
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var database = new Database();
        _ = await database.WriteAsync(
            static (transaction, cancellation) =>
            {
                _ = transaction.Create(Definition);
                return ValueTask.CompletedTask;
            },
            CancellationToken.None);
        long count = 0;
        await foreach (var row in source.ReadTableAsync("sample", CancellationToken.None))
        {
            _ = await database.WriteAsync(
                async (transaction, token) =>
                {
                    _ = await transaction.Open(Definition).InsertAsync([row.RowId], token);
                },
                CancellationToken.None);
            count++;
        }

        return count;
    }

    /// <summary>Measures bounded bulk transfer with one final publication.</summary>
    /// <returns>Committed transfer statistics.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<SqliteMigrationResult> AtomicBulk() => ImportAsync(true);

    /// <summary>Measures bounded batches published separately.</summary>
    /// <returns>Committed transfer statistics.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<SqliteMigrationResult> CommittedBatches() => ImportAsync(false);

    /// <summary>Runs one fully consumed transfer.</summary>
    /// <param name="atomic">Transaction mode.</param>
    /// <returns>Transfer statistics.</returns>
    private static async Task<SqliteMigrationResult> ImportAsync(bool atomic)
    {
        await using var stream = new MemoryStream(Tests.SqliteFixtureData.Utf8());
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        return await SqliteMigration.ImportAsync(
            new Database(),
            source,
            "sample",
            Definition,
            static row => row.RowId,
            new() { BatchRows = BatchRows, Atomic = atomic, ExpectedRows = RowCount, ExpectedColumns = PhysicalColumns },
            CancellationToken.None);
    }
}
