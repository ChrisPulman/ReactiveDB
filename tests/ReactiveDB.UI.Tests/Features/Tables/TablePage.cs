// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Features.Tables;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Tables;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Tables;

namespace ReactiveDB.UI.Tests.Features.Tables;

/// <summary>The rows of a table in a window, used with the keyboard and the mouse as a person does.</summary>
/// <param name="view">Main view.</param>
/// <param name="section">Visible section.</param>
internal sealed class TablePage(MainView view, DataSection section)
{
    /// <summary>Halves the size of an area to find its center.</summary>
    private const double Half = 0.5;

    /// <summary>Gets the main view.</summary>
    internal MainView View => view;

    /// <summary>Gets the application.</summary>
    internal AppShell Shell => view.Shell;

    /// <summary>Gets the section.</summary>
    internal DataSection Section => section;

    /// <summary>Gets the layout of the section.</summary>
    internal TableLayout Layout => (TableLayout)section.View;

    /// <summary>Gets the grid.</summary>
    internal ResultGrid Grid => Layout.Panel.Grid;

    /// <summary>Gets the rows.</summary>
    internal TableRows Rows => section.Rows!;

    /// <summary>Gets the bar for the changes that are not saved.</summary>
    internal EditBar Edits => Interface.Find<EditBar>(section.View);

    /// <summary>Gets the message of the status bar.</summary>
    internal string Message => Shell.Work.Latest.Value.Text;

    /// <summary>Opens the rows of a table and waits for them.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="session">Source, which the application closes.</param>
    /// <param name="item">Table or view.</param>
    /// <returns>The page.</returns>
    internal static async Task<TablePage> OpenAsync(MainView view, IDataSession session, CatalogItem item)
    {
        if (!SqlList.Contains(view.Shell.Sources.Items, session))
        {
            await view.Shell.Sources.AddAsync(session, null);
        }

        var page = new TablePage(view, (DataSection)view.Shell.OpenTable(session, item, SectionIds.Data)!.Current!);
        await page.SettleAsync();
        return page;
    }

    /// <summary>Runs a check with an empty ReactiveDB database in memory.</summary>
    /// <param name="script">Statements that create the tables.</param>
    /// <param name="table">Table to open.</param>
    /// <param name="check">Check.</param>
    /// <returns>Completion of the check.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task RunAsync(string script, string table, Func<TablePage, Task> check) => Interface.RunAsync(async view =>
    {
        var session = await CreateAsync(script);
        await check(await OpenAsync(view, session, new(CatalogKind.Table, table, "main")));
    });

    /// <summary>Creates a ReactiveDB database in memory.</summary>
    /// <param name="script">Statements that create the tables.</param>
    /// <returns>The session.</returns>
    internal static async Task<NativeSession> CreateAsync(string script)
    {
        var session = new NativeSession(NativeStore.CreateMemory(null), "test", "In memory");
        _ = await session.ExecuteAsync(script, CancellationToken.None);
        return session;
    }

    /// <summary>Reads the first column of a query.</summary>
    /// <param name="session">Source.</param>
    /// <param name="sql">Query.</param>
    /// <returns>Texts separated by spaces.</returns>
    internal static async Task<string> ReadAsync(IDataSession session, string sql)
    {
        var result = await session.ExecuteAsync(sql, CancellationToken.None);
        var texts = new List<string>();
        await foreach (var row in result.Rows!.Rows)
        {
            texts.Add($"{row[0]}");
        }

        return string.Join(' ', texts);
    }

    /// <summary>Clicks a row of a grid.</summary>
    /// <param name="grid">Grid.</param>
    /// <param name="row">Visible row.</param>
    internal static void ClickRow(ResultGrid grid, int row)
    {
        // A press draws the window before anything else. The rows would then move away from the place that was measured.
        Interface.Draw();
        var window = TopLevel.GetTopLevel(grid)!;
        var place = grid.TranslatePoint(new(grid.Gutter + (grid.Columns.Width(0) * Half), grid.Top(row) + (grid.RowHeight * Half)), window)!.Value;
        Avalonia.Headless.HeadlessWindowExtensions.MouseDown(window, place, MouseButton.Left);
        Avalonia.Headless.HeadlessWindowExtensions.MouseUp(window, place, MouseButton.Left);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Waits until the rows arrived and are displayed.</summary>
    /// <returns>Completion when nothing loads.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task SettleAsync() => Interface.UntilAsync(() => section.Rows is { } rows && !rows.Pages.Status.Value.IsLoading && Grid.Source is not null);

    /// <summary>Waits until the grid knows every row, because the rows are counted after the first ones are displayed.</summary>
    /// <param name="rows">Rows of the table.</param>
    /// <returns>Completion when the end of the table can be reached.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task CountedAsync(int rows) => Interface.UntilAsync(() => (int)Math.Round(Grid.Extent.Height / Grid.RowHeight) == rows);

    /// <summary>Waits until the line below the rows has a text, which it receives after the rows.</summary>
    /// <param name="text">Expected text.</param>
    /// <returns>Completion when it is displayed.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task TellsAsync(string text) => Interface.UntilAsync(() => Layout.Status.Text == text);

    /// <summary>Gets the texts of a column in display order.</summary>
    /// <param name="column">Column name.</param>
    /// <param name="count">Largest number of rows.</param>
    /// <returns>Texts separated by spaces.</returns>
    internal string Texts(string column, int count = 10)
    {
        var index = Rows.IndexOf(column);
        var texts = new List<string>();
        for (var row = 0; row < Math.Min(count, Rows.Rows.Count); row++)
        {
            texts.Add(CellText.Preview(Rows.Rows.Row(row)?[index]));
        }

        return string.Join(' ', texts);
    }

    /// <summary>Gets the text of a cell.</summary>
    /// <param name="row">Row.</param>
    /// <param name="column">Column name.</param>
    /// <returns>The text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string Text(int row, string column) => CellText.Preview(Rows.Rows.Row(row)?[Rows.IndexOf(column)]);

    /// <summary>Selects a cell and gives the grid the keyboard.</summary>
    /// <param name="row">Row.</param>
    /// <param name="column">Column name.</param>
    internal void Select(int row, string column)
    {
        _ = Grid.Focus();
        Grid.Select(row, Rows.IndexOf(column));
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Presses a key.</summary>
    /// <param name="key">Key.</param>
    /// <param name="modifiers">Held keys.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Press(PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None) => Interface.Press(view, key, modifiers);

    /// <summary>Presses a key several times.</summary>
    /// <param name="key">Key.</param>
    /// <param name="count">Number of times.</param>
    internal void Repeat(PhysicalKey key, int count)
    {
        for (var press = 0; press < count; press++)
        {
            Press(key);
        }
    }

    /// <summary>Types text.</summary>
    /// <param name="text">Text.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Type(string text) => Interface.Type(view, text);

    /// <summary>Clicks a button with a text or an accessible name.</summary>
    /// <param name="name">Text or name.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Click(string name) => Interface.Click(view, name);

    /// <summary>Clicks a column name.</summary>
    /// <param name="column">Column name.</param>
    /// <param name="modifiers">Held keys.</param>
    internal void ClickHeader(string column, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        var columns = Grid.Columns;
        var position = columns.PositionOf(Rows.IndexOf(column));
        var point = new Point(Grid.Gutter + columns.Left(position) + (columns.Width(position) * Half) - Grid.Offset.X, Grid.HeaderHeight * Half);
        var window = TopLevel.GetTopLevel(Grid)!;
        var place = Grid.TranslatePoint(point, window)!.Value;
        Avalonia.Headless.HeadlessWindowExtensions.MouseDown(window, place, MouseButton.Left, modifiers);
        Avalonia.Headless.HeadlessWindowExtensions.MouseUp(window, place, MouseButton.Left, modifiers);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Waits until a dialog is open.</summary>
    /// <returns>The dialog.</returns>
    internal async Task<DialogLayer> DialogAsync()
    {
        await Interface.UntilAsync(() => Shell.Dialogs.IsOpen);
        return Interface.Find<DialogLayer>(view);
    }

    /// <summary>Waits until every dialog is closed.</summary>
    /// <returns>Completion when the page is used again.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task ClosedAsync() => Interface.UntilAsync(() => !Shell.Dialogs.IsOpen);

    /// <summary>Saves the changes with the keyboard and waits for the result.</summary>
    /// <returns>Completion of the save.</returns>
    internal async Task SaveAsync()
    {
        Press(PhysicalKey.S, RawInputModifiers.Control);
        await Interface.UntilAsync(() => section.Saver is { IsSaving: false });
        await SettleAsync();
    }

    /// <summary>Checks that an action is explained with a message.</summary>
    /// <param name="act">Action.</param>
    /// <param name="message">Expected message.</param>
    /// <returns>Completion of the check.</returns>
    internal async Task SaysAsync(Action act, string message)
    {
        Shell.Work.Report("Ready.");
        act();
        await Assert.That(Message).IsEqualTo(message);
    }

    /// <summary>Reads the first column of a query from the source.</summary>
    /// <param name="sql">Query.</param>
    /// <returns>Texts separated by spaces.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task<string> ReadAsync(string sql) => ReadAsync(section.Session, sql);

    /// <summary>Lists the texts of the visible chips.</summary>
    /// <returns>The conditions separated by semicolons.</returns>
    internal string Chips()
    {
        var texts = new List<string>();
        foreach (var condition in section.Arrangement.Filters)
        {
            texts.Add(FilterText.Describe(condition, Rows.Format(Rows.IndexOf(condition.Column.Name))));
        }

        return string.Join("; ", texts);
    }

    /// <summary>Checks the layout of the visible page.</summary>
    /// <returns>The problems, one on each line.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string Problems() => string.Join('\n', LayoutCheck.Problems(section.View));
}
