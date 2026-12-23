// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks typed live scans of computed SQLite view columns.</summary>
public sealed class LiveRealViewScanTests
{
    /// <summary>Named view containing a literal dot.</summary>
    private const string View = "priced.view";

    /// <summary>Default SQLite schema.</summary>
    private const string Schema = "main";

    /// <summary>Computed total column.</summary>
    private const string TotalColumn = "total";

    /// <summary>Identifier ordinal in the projection.</summary>
    private const int IdOrdinal = 2;

    /// <summary>Number of records in the first requested page.</summary>
    private const int PageSize = 2;

    /// <summary>Filter threshold for the computed total.</summary>
    private const long Minimum = 10;

    /// <summary>Shared total of the two tied records.</summary>
    private const long TiedTotal = 12;

    /// <summary>Identifier of the second tied record.</summary>
    private const long SecondId = 2;

    /// <summary>Offset of the final record after filtering and ordering.</summary>
    private const long FinalOffset = 3;

    /// <summary>Identifier of the final filtered record.</summary>
    private const long FinalId = 5;

    /// <summary>Orders ties by identifier and pages projected computed values from a named view.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TypedViewScanOrdersAndPagesComputedValues()
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        await LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText =
            "CREATE TABLE sales(id INTEGER PRIMARY KEY, name TEXT, price INTEGER, quantity INTEGER); "
            + "INSERT INTO sales VALUES(1,'apple',4,3),(2,'pear',3,4),(3,'plum',2,3),(4,'lime',5,4),(5,'kiwi',2,5); "
            + "CREATE VIEW \"priced.view\" AS SELECT id, upper(name) AS display, price * quantity AS total FROM sales;");
        var database = LiveRealFixture.Database(anchor);
        var options = new RelationalScan
        {
            Columns = ["display", TotalColumn, "id"],
            Filters = [new(TotalColumn, RelationalComparison.GreaterThanOrEqual, Minimum)],
            OrderBy = [new(TotalColumn, true), new("id", false)],
            Offset = 1,
            Limit = PageSize,
        };
        var page = await SqliteLive.ScanAsync(
            database,
            View,
            Schema,
            options,
            static record => (record.GetString(0), record.GetInt64(1), record.GetInt64(IdOrdinal)),
            CancellationToken.None).ToArrayAsync();
        await Assert.That(page.Length).IsEqualTo(PageSize);
        await Assert.That(page[0]).IsEqualTo(("APPLE", TiedTotal, 1L));
        await Assert.That(page[1]).IsEqualTo(("PEAR", TiedTotal, SecondId));

        var last = await SqliteLive.ScanAsync(
            database,
            View,
            Schema,
            options with { Offset = FinalOffset },
            static record => (record.GetString(0), record.GetInt64(1), record.GetInt64(IdOrdinal)),
            CancellationToken.None).ToArrayAsync();
        await Assert.That(last.Length).IsEqualTo(1);
        await Assert.That(last[0]).IsEqualTo(("KIWI", Minimum, FinalId));
    }
}
