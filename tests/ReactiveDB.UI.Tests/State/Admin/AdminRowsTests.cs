// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Admin;
using ReactiveDB.UI.State.Admin;

namespace ReactiveDB.UI.Tests.State.Admin;

/// <summary>Checks filtering, sorting and formatting of administration lists.</summary>
public sealed class AdminRowsTests
{
    /// <summary>One mebibyte.</summary>
    private const long Megabyte = 1024 * 1024;

    /// <summary>Two mebibytes.</summary>
    private const long Two = 2 * Megabyte;

    /// <summary>Largest size of the example.</summary>
    private const long Big = 30 * Megabyte;

    /// <summary>Middle size of the example.</summary>
    private const long Middle = 4 * Megabyte;

    /// <summary>Smallest size of the example.</summary>
    private const long Small = 900;

    /// <summary>Rows of the example.</summary>
    private const int Rows = 4;

    /// <summary>Number with thousands.</summary>
    private const long Thousands = 12_345;

    /// <summary>Share in percent.</summary>
    private const double Share = 99.56;

    /// <summary>Duration below the shortest one that is shown, in seconds.</summary>
    private const double Instant = 0.0004;

    /// <summary>Numbers sort by size, although the user sees text, and a third press restores the order of the source.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SortsByValue()
    {
        var rows = Create();
        rows.SortBy(1);
        await Assert.That(Names(rows)).IsEqualTo("big middle small none");
        rows.SortBy(1);
        await Assert.That(Names(rows)).IsEqualTo("none small middle big");
        rows.SortBy(1);
        await Assert.That(Names(rows)).IsEqualTo("small big none middle");
        rows.SortBy(0);
        await Assert.That(Names(rows)).IsEqualTo("big middle none small");
    }

    /// <summary>The filter searches what the user sees, and the sort order stays when rows are replaced.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FiltersShownText()
    {
        var rows = Create();
        rows.SortBy(1);
        rows.Filter(" mib ");
        await Assert.That(Names(rows)).IsEqualTo("big middle");
        await Assert.That(rows.Total).IsEqualTo(Rows);
        rows.Filter(string.Empty);
        rows.Replace(new(rows.Visible[0].Table.Columns, [["one", 1L], ["two", Small]]));
        await Assert.That(Names(rows)).IsEqualTo("two one");
        await Assert.That(rows.Find(rows.Visible[1], 1)).IsEqualTo(1);
        rows.Replace(new(rows.Visible[0].Table.Columns, [["two", Small]]));
        await Assert.That(rows.Find(new(new([], []), ["one"]), 1)).IsEqualTo(-1);
    }

    /// <summary>Every format has a readable text, whatever type a source returns.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FormatsValues()
    {
        await Assert.That(AdminText.Format(Thousands, AdminFormat.Text)).IsEqualTo("12,345");
        await Assert.That(AdminText.Format(Two, AdminFormat.Size)).IsEqualTo("2 MiB");
        await Assert.That(AdminText.Format(Two.ToString(System.Globalization.CultureInfo.InvariantCulture), AdminFormat.Size)).IsEqualTo("2 MiB");
        await Assert.That(AdminText.Format(Share, AdminFormat.Percent)).IsEqualTo("99.6%");
        await Assert.That(AdminText.Format(Instant, AdminFormat.Seconds)).IsEqualTo("< 1 ms");
        await Assert.That(AdminText.Format(0, AdminFormat.Seconds)).IsEqualTo("0 ms");
        await Assert.That(AdminText.Format(1, AdminFormat.YesNo)).IsEqualTo("yes");
        await Assert.That(AdminText.Format("off", AdminFormat.YesNo)).IsEqualTo("no");
        await Assert.That(AdminText.Format(null, AdminFormat.Size)).IsEmpty();
        await Assert.That(AdminText.Format(new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Unspecified), AdminFormat.Time)).IsEqualTo("2026-01-02 03:04:05");
        await Assert.That(AdminText.Display(Small, AdminFormat.Text)).IsEqualTo(Small);
    }

    /// <summary>Creates a list with names and sizes.</summary>
    /// <returns>The rows.</returns>
    private static AdminRows Create()
    {
        var rows = new AdminRows();
        rows.Replace(new([new("Name"), new("Size", AdminFormat.Size)], [["small", Small], ["big", Big], ["none", null], ["middle", Middle]]));
        return rows;
    }

    /// <summary>Lists the first column.</summary>
    /// <param name="rows">Rows.</param>
    /// <returns>Names in display order.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Names(AdminRows rows)
    {
        var names = new List<object?>();
        foreach (var row in rows.Visible)
        {
            names.Add(row.Values[0]);
        }

        return string.Join(' ', names);
    }
}
