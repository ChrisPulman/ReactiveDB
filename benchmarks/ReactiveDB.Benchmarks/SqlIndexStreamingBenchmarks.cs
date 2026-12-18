// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares identical predicates before and after index creation.</summary>
[System.Diagnostics.DebuggerDisplay("SQL index benchmarks")]
[MemoryDiagnoser]
public class SqlIndexStreamingBenchmarks
{
    /// <summary>Point predicate on a unique field.</summary>
    private const string Point = "SELECT id FROM items WHERE code IN (40001, 40001, 999999)";

    /// <summary>Predicate with one hundred matches.</summary>
    private const string Group = "SELECT id FROM items WHERE category IN (17, 18, 19, 20, 17, 999999)";

    /// <summary>Table before index creation.</summary>
    private DatabaseSnapshot _before = null!;

    /// <summary>Table after index creation.</summary>
    private DatabaseSnapshot _after = null!;

    /// <summary>Captures snapshots sharing one hundred thousand records.</summary>
    /// <returns>Setup task.</returns>
    /// <exception cref="InvalidOperationException">A lookup or a scan returned the wrong row count.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        var db = new Database();
        var token = CancellationToken.None;
        const string insert = "INSERT INTO items SELECT i, i + 1, i % 1000 FROM range(100000) t(i)";
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id BIGINT PRIMARY KEY, code BIGINT, category INT)", token).ConfigureAwait(false);
        _ = await db.ExecuteSqlAsync(insert, token).ConfigureAwait(false);
        _before = db.Current;
        _ = await db.ExecuteSqlAsync("CREATE UNIQUE INDEX by_code ON items(code)", token).ConfigureAwait(false);
        _ = await db.ExecuteSqlAsync("CREATE INDEX by_category ON items(category)", token).ConfigureAwait(false);
        _after = db.Current;
        const int expectedGroup = 400;
        if (await PointScan().ConfigureAwait(false) != 1 || await PointLookup().ConfigureAwait(false) != 1
            || await GroupScan().ConfigureAwait(false) != expectedGroup || await GroupLookup().ConfigureAwait(false) != expectedGroup)
        {
            throw new InvalidOperationException("Index benchmark returned an incorrect row count.");
        }
    }

    /// <summary>Scans for one row.</summary>
    /// <returns>Match count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> PointScan() => _before.QuerySql(Point, CancellationToken.None).CountAsync();

    /// <summary>Looks up one owner.</summary>
    /// <returns>Match count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> PointLookup() => _after.QuerySql(Point, CancellationToken.None).CountAsync();

    /// <summary>Scans for one group.</summary>
    /// <returns>Match count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> GroupScan() => _before.QuerySql(Group, CancellationToken.None).CountAsync();

    /// <summary>Looks up one group.</summary>
    /// <returns>Match count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> GroupLookup() => _after.QuerySql(Group, CancellationToken.None).CountAsync();
}
