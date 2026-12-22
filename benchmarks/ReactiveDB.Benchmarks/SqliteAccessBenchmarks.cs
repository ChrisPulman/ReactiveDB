// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using ReactiveDB.Tests;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares filtered scans with directed snapshot row access.</summary>
[MemoryDiagnoser]
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory)]
[DebuggerDisplay("Target row = {_rowId}")]
public class SqliteAccessBenchmarks
{
    /// <summary>Fixture table name.</summary>
    private const string TableName = "sample";

    /// <summary>Number of rows at the end of the range.</summary>
    private const int Width = 5;

    /// <summary>Existing generated reference database.</summary>
    private byte[] _database = [];

    /// <summary>Target near the end of the table.</summary>
    private long _rowId;

    /// <summary>Inclusive lower range bound.</summary>
    private long _minimum;

    /// <summary>Loads the fixture and selects its final rows.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task Setup()
    {
        _database = SqliteFixtureData.Utf8();
        await using var stream = new MemoryStream(_database, false);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var ids = new List<long>();
        await foreach (var row in snapshot.ReadTableAsync(TableName, CancellationToken.None))
        {
            ids.Add(row.RowId);
        }

        _rowId = ids[^1];
        _minimum = ids[Math.Max(0, ids.Count - Width)];
    }

    /// <summary>Scans the complete table to find its final row.</summary>
    /// <returns>The matching row.</returns>
    [Benchmark(Baseline = true)]
    [BenchmarkCategory("Point")]
    public async Task<SqliteRow?> ScanPoint()
    {
        await using var stream = new MemoryStream(_database, false);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        SqliteRow? result = null;
        await foreach (var row in snapshot.ReadTableAsync(TableName, CancellationToken.None))
        {
            if (row.RowId == _rowId)
            {
                result = row;
            }
        }

        return result;
    }

    /// <summary>Fetches the final row through directed access.</summary>
    /// <returns>The matching row.</returns>
    [Benchmark]
    [BenchmarkCategory("Point")]
    public async Task<SqliteRow?> Point()
    {
        await using var stream = new MemoryStream(_database, false);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        return await snapshot.ReadRowAsync(TableName, _rowId, CancellationToken.None);
    }

    /// <summary>Filters a complete scan to the final inclusive range.</summary>
    /// <returns>The matching rows.</returns>
    [Benchmark(Baseline = true)]
    [BenchmarkCategory("Range")]
    public async Task<List<SqliteRow>> ScanRange()
    {
        await using var stream = new MemoryStream(_database, false);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var result = new List<SqliteRow>();
        await foreach (var row in snapshot.ReadTableAsync(TableName, CancellationToken.None))
        {
            if (row.RowId >= _minimum && row.RowId <= _rowId)
            {
                result.Add(row);
            }
        }

        return result;
    }

    /// <summary>Reads the final inclusive range through directed access.</summary>
    /// <returns>The matching rows.</returns>
    [Benchmark]
    [BenchmarkCategory("Range")]
    public async Task<List<SqliteRow>> Range()
    {
        await using var stream = new MemoryStream(_database, false);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var result = new List<SqliteRow>();
        await foreach (var row in snapshot.ReadRowRangeAsync(TableName, _minimum, _rowId, CancellationToken.None))
        {
            result.Add(row);
        }

        return result;
    }
}
