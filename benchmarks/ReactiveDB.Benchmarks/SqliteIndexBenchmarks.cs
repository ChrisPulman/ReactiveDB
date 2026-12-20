// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares streaming and materializing the same SQLite index records.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("SQLite index traversal")]
public class SqliteIndexBenchmarks
{
    /// <summary>The number of records in the immutable source fixture.</summary>
    private const int RowCount = 600;

    /// <summary>The shared source bytes, never modified by either benchmark.</summary>
    private readonly byte[] _bytes = ReactiveDB.Tests.SqliteIndexFixtures.Large();

    /// <summary>Streams every record without retaining the result set.</summary>
    /// <returns>The verified number of records consumed.</returns>
    [Benchmark(Baseline = true, OperationsPerInvoke = RowCount)]
    public async Task<int> Streaming()
    {
        await using var stream = new MemoryStream(_bytes, false);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var count = 0;
        await foreach (var row in snapshot.ReadWithoutRowIdAsync("events", CancellationToken.None))
        {
            count++;
        }

        return VerifyCount(count);
    }

    /// <summary>Materializes every record into an array.</summary>
    /// <returns>The verified number of records materialized.</returns>
    [Benchmark(OperationsPerInvoke = RowCount)]
    public async Task<int> Materializing()
    {
        await using var stream = new MemoryStream(_bytes, false);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var rows = await snapshot.ReadWithoutRowIdAsync("events", CancellationToken.None).ToArrayAsync();
        return VerifyCount(rows.Length);
    }

    /// <summary>Rejects incomplete traversals so measurements represent equal work.</summary>
    /// <param name="count">The number of consumed records.</param>
    /// <returns>The verified count.</returns>
    /// <exception cref="InvalidOperationException">The fixture row count changed.</exception>
    private static int VerifyCount(int count)
    {
        if (count != RowCount)
        {
            throw new InvalidOperationException($"Expected {RowCount} SQLite records, received {count}.");
        }

        return count;
    }
}
