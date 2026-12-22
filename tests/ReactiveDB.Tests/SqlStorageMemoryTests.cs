// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB.Tests;

/// <summary>Verifies logical storage estimates without executing views.</summary>
public sealed class SqlStorageMemoryTests
{
    /// <summary>Second record key.</summary>
    private const int Second = 2;

    /// <summary>Third record key.</summary>
    private const int Third = 3;

    /// <summary>Expected Slots.</summary>
    private const long ExpectedSlots = 5L;

    /// <summary>Empty catalogs and unresolved views allocate no row slots.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyCatalogAndViewsHaveNoSlots()
    {
        var tables = ImmutableDictionary<string, ITableState>.Empty;
        await Assert.That(SqlStorageMemory.Estimate(tables, CancellationToken.None)).IsEqualTo(0L);
        tables = tables.Add("view", new SqlView("SELECT * FROM missing", ["id"]));
        tables = tables.Add("empty", new SqlTable("id INT, name TEXT"));
        await Assert.That(SqlStorageMemory.Estimate(tables, CancellationToken.None)).IsEqualTo(0L);
    }

    /// <summary>Physical row counts and column metadata determine the estimate.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CountsSlotsAcrossTablesAndSkipsViews()
    {
        var first = new SqlTable("id INT, name TEXT");
        _ = await first.Data.InsertAsync([new SqlRecord(1, [1, "one"]), new SqlRecord(Second, [Second, "two"])]);
        var second = new SqlTable("id INT");
        _ = await second.Data.InsertAsync([new SqlRecord(Third, [Third])]);
        var tables = ImmutableDictionary<string, ITableState>.Empty
            .Add("first", first)
            .Add("second", second)
            .Add("view", new SqlView("SELECT * FROM missing", ["id"]));
        await Assert.That(SqlStorageMemory.Estimate(tables, CancellationToken.None)).IsEqualTo(ExpectedSlots * IntPtr.Size);
    }
}
