// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks typed, ordered pagination on the live server fixture.</summary>
public sealed class ServerPagingTests
{
    /// <summary>Read-only seeded table.</summary>
    private const string Table = "rx_events";

    /// <summary>Identifier column.</summary>
    private const string Id = "id";

    /// <summary>Device column.</summary>
    private const string Device = "device";

    /// <summary>Nullable measurement column.</summary>
    private const string Reading = "reading";

    /// <summary>Device name shared by two fixture rows.</summary>
    private const string Alpha = "alpha";

    /// <summary>First identifier in the descending page.</summary>
    private const int Fourth = 4;

    /// <summary>Second identifier in the descending page.</summary>
    private const int Third = 3;

    /// <summary>Third identifier in the descending page.</summary>
    private const int Second = 2;

    /// <summary>Fourth row measurement.</summary>
    private const int FourthReading = 40;

    /// <summary>Third row measurement.</summary>
    private const int ThirdReading = 30;

    /// <summary>Projects a descending page with a nullable final measurement.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DescendingOffsetAndLimit()
    {
        var fixture = await ServerFixture.OpenAsync();
        var scan = new RelationalScan { Columns = [Device, Id, Reading], OrderBy = [new(Id, true)], Offset = 1, Limit = Third };
        var rows = await fixture.ScanAsync(
            Table,
            scan,
            static row => (Device: row.GetString(0), Id: row.GetInt32(1), Reading: row.IsDBNull(Second) ? (int?)null : row.GetInt32(Second)),
            CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Third);
        await Assert.That(rows[0]).IsEqualTo((Alpha, Fourth, (int?)FourthReading));
        await Assert.That(rows[1]).IsEqualTo(("gamma", Third, (int?)ThirdReading));
        await Assert.That(rows[Second]).IsEqualTo(("beta", Second, (int?)null));
    }

    /// <summary>Orders equal device values by the requested secondary identifier direction.</summary>
    /// <param name="descending">Whether the identifier tie-breaker descends.</param>
    /// <param name="first">Expected first identifier.</param>
    /// <param name="second">Expected second identifier.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false, 1, Fourth)]
    [Arguments(true, Fourth, 1)]
    public async Task MultiColumnTieOrdering(bool descending, int first, int second)
    {
        var fixture = await ServerFixture.OpenAsync();
        var scan = new RelationalScan { Columns = [Id, Device], OrderBy = [new(Device, false), new(Id, descending)], Limit = Second };
        var rows = await fixture.ScanAsync(
            Table,
            scan,
            static row => (Id: row.GetInt32(0), Device: row.GetString(1)),
            CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Second);
        await Assert.That(rows[0]).IsEqualTo((first, Alpha));
        await Assert.That(rows[1]).IsEqualTo((second, Alpha));
    }

    /// <summary>An offset beyond the final row produces an empty typed sequence.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task OffsetBeyondEndIsEmpty()
    {
        const int beyondEnd = 10;
        var fixture = await ServerFixture.OpenAsync();
        var scan = new RelationalScan { Columns = [Id], OrderBy = [new(Id, true)], Offset = beyondEnd, Limit = Second };
        var rows = await fixture.ScanAsync(Table, scan, static row => row.GetInt32(0), CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(0);
    }
}
