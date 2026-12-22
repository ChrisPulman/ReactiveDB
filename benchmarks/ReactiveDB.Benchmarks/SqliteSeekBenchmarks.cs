// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares filtering a complete SQLite index with an equality-prefix seek.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("Expected matches = 10")]
public class SqliteSeekBenchmarks
{
    /// <summary>The composite index name.</summary>
    private const string IndexName = "ix_mix";

    /// <summary>The selected leading key.</summary>
    private const long TargetKey = 10L;

    /// <summary>The expected number of matching physical records.</summary>
    private const int ExpectedCount = 10;

    /// <summary>The leading key position in each physical index record.</summary>
    private const int KeyPosition = 0;

    /// <summary>The immutable database fixture.</summary>
    private byte[] _bytes = [];

    /// <summary>Loads the shared composite-index fixture.</summary>
    [GlobalSetup]
    public void Setup() => _bytes = ReactiveDB.Tests.SqliteSeekFixture.Data();

    /// <summary>Scans every physical index record and filters its leading key.</summary>
    /// <returns>The verified matching record count.</returns>
    [Benchmark(Baseline = true)]
    public async Task<int> FullIndexScan()
    {
        await using var stream = new MemoryStream(_bytes, false);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        return await CountAsync(snapshot.ReadIndexRangeAsync(IndexName, [], [], CancellationToken.None));
    }

    /// <summary>Seeks directly to records whose leading key equals the target.</summary>
    /// <returns>The verified matching record count.</returns>
    [Benchmark]
    public async Task<int> EqualityPrefixSeek()
    {
        await using var stream = new MemoryStream(_bytes, false);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        return await CountAsync(snapshot.SeekIndexAsync(IndexName, [TargetKey], CancellationToken.None));
    }

    /// <summary>Consumes physical records containing a key, tag, and rowid.</summary>
    /// <param name="rows">The physical index records.</param>
    /// <returns>The verified matching count.</returns>
    /// <exception cref="InvalidOperationException">The matching count differs from the fixture contract.</exception>
    private static async Task<int> CountAsync(IAsyncEnumerable<IReadOnlyList<object?>> rows)
    {
        var count = 0;
        await foreach (var row in rows)
        {
            if (row[KeyPosition] is long key && key == TargetKey)
            {
                count++;
            }
        }

        if (count != ExpectedCount)
        {
            throw new InvalidOperationException($"Expected {ExpectedCount} SQLite index records, received {count}.");
        }

        return count;
    }
}
