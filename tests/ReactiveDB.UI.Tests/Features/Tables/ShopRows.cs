// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Features.Tables;

/// <summary>A small table with keys that leave gaps, so that others can add rows above, between and below its rows.</summary>
internal static class ShopRows
{
    /// <summary>Name of the table.</summary>
    internal const string Table = "items";

    /// <summary>Column with a text.</summary>
    internal const string Name = "name";

    /// <summary>Column with a date.</summary>
    internal const string Bought = "bought";

    /// <summary>Key of the table.</summary>
    internal const string Id = "id";

    /// <summary>Column that refers to another table.</summary>
    internal const string Kind = "kind_id";

    /// <summary>Button that takes a row of another table.</summary>
    internal const string Choose = "Choose";

    /// <summary>Adds a row before all others.</summary>
    internal const string Earlier = "INSERT INTO items VALUES (1, 'New', 1, NULL, NULL)";

    /// <summary>Deletes the first row.</summary>
    internal const string Removal = "DELETE FROM items WHERE id = 2";

    /// <summary>Every row in the order of the key.</summary>
    internal const string Everything = "SELECT id || name FROM items ORDER BY id";

    /// <summary>Rows that nobody changed.</summary>
    internal const string Unchanged = "2Apple 3Hammer 5Nail";

    /// <summary>Number of rows at the start.</summary>
    internal const int Rows = 3;

    /// <summary>Tables with a foreign key, a date and a list.</summary>
    private const string Shop = """
        CREATE TABLE kinds (id INTEGER PRIMARY KEY, title VARCHAR);
        INSERT INTO kinds VALUES (1, 'Fruit'), (2, 'Tool'), (3, 'Metal tool');
        CREATE TABLE items (id INTEGER PRIMARY KEY, name VARCHAR NOT NULL, kind_id INTEGER REFERENCES kinds(id), bought DATE, sold BOOLEAN);
        INSERT INTO items VALUES (2, 'Apple', 1, DATE '2026-03-10', FALSE), (3, 'Hammer', 1, NULL, NULL), (5, 'Nail', 1, NULL, NULL);
        """;

    /// <summary>Runs a check with the rows of a ReactiveDB database whose requests can be stopped.</summary>
    /// <param name="check">Check.</param>
    /// <returns>Completion of the check.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task RunAsync(Func<TablePage, HeldSession, Task> check) => Interface.RunAsync(async view =>
    {
        var session = new HeldSession(await TablePage.CreateAsync(Shop));
        var page = await TablePage.OpenAsync(view, session, new(CatalogKind.Table, Table, "main"));
        await page.CountedAsync(Rows);
        await Assert.That(await page.ReadAsync(Everything)).IsEqualTo(Unchanged);
        await check(page, session);
    });

    /// <summary>Changes the table as somebody else does, and reads the rows again.</summary>
    /// <param name="page">Page.</param>
    /// <param name="sql">Change.</param>
    /// <param name="count">Number of rows afterwards.</param>
    /// <returns>Completion when the rows are displayed.</returns>
    internal static async Task RefreshAsync(TablePage page, string sql, int count)
    {
        _ = await page.Section.Session.ExecuteAsync(sql, CancellationToken.None);
        page.Press(PhysicalKey.F5);
        await ShownAsync(page, count);
    }

    /// <summary>Changes the table as somebody else does, and stops the refresh while it reads the rows.</summary>
    /// <param name="page">Page.</param>
    /// <param name="session">Source.</param>
    /// <param name="sql">Change.</param>
    /// <returns>The gate, which lets the refresh go on.</returns>
    internal static async Task<RequestGate> StartRefreshAsync(TablePage page, HeldSession session, string sql)
    {
        _ = await session.ExecuteAsync(sql, CancellationToken.None);
        var reading = session.Hold(nameof(session.OpenReader));
        page.Press(PhysicalKey.F5);
        await Interface.UntilAsync(() => reading.IsReached);
        return reading;
    }

    /// <summary>Waits until the grid displays a number of rows and the selection has followed them.</summary>
    /// <param name="page">Page.</param>
    /// <param name="count">Number of rows.</param>
    /// <returns>Completion when the rows are displayed.</returns>
    internal static async Task ShownAsync(TablePage page, int count)
    {
        await Interface.UntilAsync(() => page.Rows.Pages.Count == count);
        await page.CountedAsync(count);
        await page.SettleAsync();
    }

    /// <summary>Opens the form of the first row at one of its fields.</summary>
    /// <param name="page">Page.</param>
    /// <param name="column">Column name.</param>
    /// <returns>Completion when the field has the keyboard.</returns>
    internal static async Task OpenFormAsync(TablePage page, string column)
    {
        page.Select(0, column);
        page.Press(PhysicalKey.Enter, RawInputModifiers.Alt);
        await Interface.UntilAsync(() => page.Layout.Form is { IsVisible: true, IsKeyboardFocusWithin: true });
    }

    /// <summary>Opens the rows to which the first row can refer.</summary>
    /// <param name="page">Page.</param>
    /// <returns>The dialog and its rows.</returns>
    internal static async Task<(DialogLayer Dialog, ResultGrid Grid)> LookUpAsync(TablePage page)
    {
        page.Select(0, Kind);
        page.Press(PhysicalKey.F2);
        page.Press(PhysicalKey.F4);
        var dialog = await page.DialogAsync();
        var grid = Interface.Find<ResultGrid>(dialog);
        await Interface.UntilAsync(() => grid.Source?.Count == Rows && grid.Bounds.Height > 0);
        return (dialog, grid);
    }
}
