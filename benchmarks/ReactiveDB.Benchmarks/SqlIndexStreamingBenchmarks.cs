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

    /// <summary>Ordered page over four uniform groups.</summary>
    private const string GroupPage = "SELECT id FROM items WHERE category IN (17, 18, 19, 20, 17, 999999) ORDER BY id DESC LIMIT 10 OFFSET 5";

    /// <summary>Ordered page over one dominant group and one small group.</summary>
    private const string SkewPage = "SELECT id FROM items WHERE hot IN (0, 17, 17, 999999) ORDER BY id DESC LIMIT 10 OFFSET 5";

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
        const string insert = "INSERT INTO items SELECT i, i + 1, i % 1000, CASE WHEN i < 50000 THEN 0 ELSE i % 1000 END FROM range(100000) t(i)";
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id BIGINT PRIMARY KEY, code BIGINT, category INT, hot INT)", token).ConfigureAwait(false);
        _ = await db.ExecuteSqlAsync(insert, token).ConfigureAwait(false);
        _before = db.Current;
        _ = await db.ExecuteSqlAsync("CREATE UNIQUE INDEX by_code ON items(code)", token).ConfigureAwait(false);
        _ = await db.ExecuteSqlAsync("CREATE INDEX by_category ON items(category)", token).ConfigureAwait(false);
        _ = await db.ExecuteSqlAsync("CREATE INDEX by_hot ON items(hot)", token).ConfigureAwait(false);
        _after = db.Current;
        const int expectedGroup = 400;
        const int page = 10;
        if (await PointScan().ConfigureAwait(false) != 1 || await PointLookup().ConfigureAwait(false) != 1
            || await GroupScan().ConfigureAwait(false) != expectedGroup || await GroupLookup().ConfigureAwait(false) != expectedGroup
            || await GroupPageScan().ConfigureAwait(false) != page || await GroupPageLookup().ConfigureAwait(false) != page
            || await SkewPageScan().ConfigureAwait(false) != page || await SkewPageLookup().ConfigureAwait(false) != page)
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

    /// <summary>Scans for an ordered page of four groups.</summary>
    /// <returns>Page size.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> GroupPageScan() => _before.QuerySql(GroupPage, CancellationToken.None).CountAsync();

    /// <summary>Streams four disjoint groups into an ordered page.</summary>
    /// <returns>Page size.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> GroupPageLookup() => _after.QuerySql(GroupPage, CancellationToken.None).CountAsync();

    /// <summary>Scans for an ordered page of skewed groups.</summary>
    /// <returns>Page size.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> SkewPageScan() => _before.QuerySql(SkewPage, CancellationToken.None).CountAsync();

    /// <summary>Streams skewed disjoint groups into an ordered page.</summary>
    /// <returns>Page size.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> SkewPageLookup() => _after.QuerySql(SkewPage, CancellationToken.None).CountAsync();
}
