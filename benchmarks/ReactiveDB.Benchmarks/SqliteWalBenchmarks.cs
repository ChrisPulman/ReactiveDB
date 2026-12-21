// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using BenchmarkDotNet.Attributes;
using ReactiveDB.Tests;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares complete WAL snapshot reads with an equivalent checkpointed database.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("Frames = {Frames}")]
public class SqliteWalBenchmarks
{
    /// <summary>Fixture page size.</summary>
    private const int PageSize = 512;

    /// <summary>Root page containing the sample rows.</summary>
    private const uint SampleRootPage = 2;

    /// <summary>Original WAL-mode database.</summary>
    private byte[] _database = [];

    /// <summary>Committed repeated page images.</summary>
    private byte[] _wal = [];

    /// <summary>Equivalent standalone checkpoint.</summary>
    private byte[] _checkpoint = [];

    /// <summary>Gets or sets the number of committed frames to scan.</summary>
    [Params(1, 128, 4096)]
    public int Frames { get; set; }

    /// <summary>Creates equivalent inputs and compares every row and physical value before timing.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">The snapshots contain different rows or values.</exception>
    [GlobalSetup]
    public async Task Setup()
    {
        _database = SqliteWalBuilder.Base();
        _checkpoint = (byte[])_database.Clone();
        _checkpoint[18] = 1;
        _checkpoint[19] = 1;
        var frames = new (uint Page, uint Size, byte[] Data)[Frames];
        var page = _database.AsSpan(PageSize, PageSize).ToArray();
        for (var index = 0; index < frames.Length; index++)
        {
            frames[index] = (SampleRootPage, (uint)(_database.Length / PageSize), page);
        }

        _wal = SqliteWalBuilder.Build(PageSize, false, frames);
        var expected = await Checkpointed();
        var actual = await Wal();
        if (expected.Count == 0 || expected.Count != actual.Count)
        {
            throw new InvalidOperationException("Snapshot row counts differ or the fixture is empty.");
        }

        for (var index = 0; index < expected.Count; index++)
        {
            var left = expected[index];
            var right = actual[index];
            if (left.RowId != right.RowId || left.Values.Count != right.Values.Count)
            {
                throw new InvalidOperationException("Snapshot row identities differ.");
            }

            for (var column = 0; column < left.Values.Count; column++)
            {
                if (!PhysicalValuesEqual(left.Values[column], right.Values[column]))
                {
                    throw new InvalidOperationException("Snapshot physical values differ.");
                }
            }
        }
    }

    /// <summary>Opens and materializes every row from the equivalent standalone database.</summary>
    /// <returns>All physical rows.</returns>
    [Benchmark(Baseline = true)]
    public async Task<List<SqliteRow>> Checkpointed()
    {
        await using var database = new MemoryStream(_checkpoint, false);
        await using var snapshot = await SqliteSnapshot.OpenAsync(database, true, CancellationToken.None);
        return await ReadRows(snapshot);
    }

    /// <summary>Opens the logical committed snapshot and materializes every row.</summary>
    /// <returns>All physical rows.</returns>
    [Benchmark]
    public async Task<List<SqliteRow>> Wal()
    {
        await using var database = new MemoryStream(_database, false);
        await using var wal = new MemoryStream(_wal, false);
        await using var snapshot = await SqliteSnapshot.OpenWalAsync(database, wal, true, CancellationToken.None);
        return await ReadRows(snapshot);
    }

    /// <summary>Compares physical scalar values and binary contents.</summary>
    /// <param name="left">Expected physical value.</param>
    /// <param name="right">Actual physical value.</param>
    /// <returns>Whether both physical values are equal.</returns>
    private static bool PhysicalValuesEqual(object? left, object? right) => left is byte[] bytes
        ? right is byte[] other && bytes.AsSpan().SequenceEqual(other)
        : Equals(left, right);

    /// <summary>Consumes the complete sample table through the same path for both inputs.</summary>
    /// <param name="snapshot">Opened snapshot.</param>
    /// <returns>All physical rows.</returns>
    private static async Task<List<SqliteRow>> ReadRows(SqliteSnapshot snapshot)
    {
        var rows = new List<SqliteRow>();
        await foreach (var row in snapshot.ReadTableAsync("sample", CancellationToken.None))
        {
            rows.Add(row);
        }

        return rows;
    }
}
