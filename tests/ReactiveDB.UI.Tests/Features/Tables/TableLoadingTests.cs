// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Features.Tables;

/// <summary>Tests of a source that is slow or stops, as a person sees it.</summary>
[NotInParallel]
public sealed class TableLoadingTests
{
    /// <summary>Rows of the table, which are several pages.</summary>
    private const int Total = 1000;

    /// <summary>Row outside the first page.</summary>
    private const int Distant = 700;

    /// <summary>Status with every row.</summary>
    private const string Everything = "1,000 rows";

    /// <summary>Column with the key.</summary>
    private const string Id = "id";

    /// <summary>Column that the table receives while it is shown.</summary>
    private const string NewColumn = ";phone VARCHAR";

    /// <summary>Button that stops the source.</summary>
    private const string Stop = "Cancel";

    /// <summary>Gets a task that does not complete.</summary>
    private static Task Never => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously).Task;

    /// <summary>Loading the first rows can be canceled and started again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FirstRowsCanBeCanceled() => Interface.RunAsync(static async view =>
    {
        var session = new SlowSession(Total) { Wait = Never };
        await view.Shell.Sources.AddAsync(session, null);
        var section = (UI.Features.Tables.DataSection)view.Shell.OpenTable(session, new(CatalogKind.Table, SlowSession.Table, null), UI.Shell.SectionIds.Data)!.Current!;
        var page = new TablePage(view, section);
        await Interface.UntilAsync(() => page.Layout.Note == "Loading rows…");
        page.Click(Stop);
        await Interface.UntilAsync(() => page.Layout.Note == "Loading was canceled.");
        await Assert.That(page.Layout.Status.Text).IsEqualTo("The rows could not be read.");
        session.Wait = Task.CompletedTask;
        page.Click("Try again");
        await Interface.UntilAsync(() => page.Layout.Status.Text == Everything);
        await Assert.That(page.Layout.Note).IsEmpty();
        await Assert.That(page.Text(0, Id)).IsEqualTo("0");
    });

    /// <summary>A slow order can be canceled. The earlier rows stay with their order, and more of them can be loaded.</summary>
    /// <param name="usesKeyboard">Whether Escape is pressed instead of the button.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SlowOrderCanBeCanceled(bool usesKeyboard) => Interface.RunAsync(async view =>
    {
        var session = new SlowSession(Total);
        var page = await TablePage.OpenAsync(view, session, new(CatalogKind.Table, SlowSession.Table, null));
        await Interface.UntilAsync(() => page.Layout.Status.Text == Everything);
        session.Wait = Never;
        page.Select(0, Id);
        await page.Shell.Commands.RunAsync("rows-sort-descending", page.Shell.Target);
        await Interface.UntilAsync(() => page.Layout.Cancel.IsEffectivelyVisible);
        await Assert.That(page.Grid.Sorts.Count).IsEqualTo(1);
        await Assert.That(page.Problems()).IsEmpty();
        if (usesKeyboard)
        {
            page.Press(PhysicalKey.Escape);
        }
        else
        {
            page.Click(Stop);
        }

        await page.SettleAsync();
        await Interface.UntilAsync(() => !page.Layout.Cancel.IsVisible);
        await Assert.That(page.Grid.Sorts).IsEmpty();
        await Assert.That(page.Text(0, Id)).IsEqualTo("0");
        await Assert.That(page.Grid.IsFocused).IsTrue();
        session.Wait = Task.CompletedTask;
        page.Grid.GoTo(Distant);
        await Interface.UntilAsync(() => page.Text(Distant, Id) == $"{Distant}");
    });

    /// <summary>A table that is open through one connection is opened again through another one to the same server, which can have another user.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EachConnectionHasItsOwnPage() => Interface.RunAsync(static async view =>
    {
        var (first, second) = (new SlowSession(1), new SlowSession(1));
        _ = await TablePage.OpenAsync(view, first, new(CatalogKind.Table, SlowSession.Table, null));
        var page = await TablePage.OpenAsync(view, second, new(CatalogKind.Table, SlowSession.Table, null));
        await Assert.That(page.Section.Session).IsSameReferenceAs(second);
        await Assert.That(page.Shell.Pages.Items[^1].Session).IsSameReferenceAs(second);
    });

    /// <summary>The rows that stay visible during a slow search are not called its result, and the time is counted.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EarlierRowsAreNotFoundRows() => Interface.RunAsync(static async view =>
    {
        var session = new SlowSession(Total);
        var page = await TablePage.OpenAsync(view, session, new(CatalogKind.Table, SlowSession.Table, null));
        await page.CountedAsync(Total);
        session.Wait = Never;
        page.Layout.Find.Text = "x";
        await Interface.UntilAsync(() => page.Layout.Cancel.IsEffectivelyVisible);
        await Assert.That(page.Layout.Status.Text).IsEqualTo("1,000 rows, loading…");
        await Interface.UntilAsync(() => page.Layout.Elapsed.Text is { Length: > 0 });
        page.Click(Stop);
        await Interface.UntilAsync(() => page.Layout.Elapsed.Text is { Length: 0 });
    });

    /// <summary>A cell that the user changes while the table is opened again is kept, and so are the rows around it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LateChangeIsKept() => Interface.RunAsync(static async view =>
    {
        const string word = "changed";
        var opened = new TaskCompletionSource<TableModel>(TaskCreationOptions.RunContinuationsAsynchronously);
        var requests = 0;
        var session = new SlowSession(Total) { Editor = new PlainEditor() };
        var page = await TablePage.OpenAsync(view, session, new(CatalogKind.Table, SlowSession.Table, null));
        session.Describe = () => Interlocked.Increment(ref requests) == 1 ? Task.FromResult(SlowSession.Definition(NewColumn)) : opened.Task;
        page.Press(PhysicalKey.F5);
        await Interface.UntilAsync(() => Volatile.Read(ref requests) > 1);
        page.Select(0, "name");
        page.Type(word);
        page.Press(PhysicalKey.Enter);
        await Assert.That(page.Rows.HasChanges).IsTrue();
        opened.SetResult(SlowSession.Definition(NewColumn));
        await Interface.UntilAsync(() => page.Message.StartsWith("The structure of this table changed.", StringComparison.Ordinal));
        await Assert.That(page.Text(0, "name")).IsEqualTo(word);
        await Assert.That(page.Section.IsChanged).IsTrue();
        page.Press(PhysicalKey.Z, RawInputModifiers.Control);
        await Assert.That(page.Section.IsChanged).IsFalse();
        page.Press(PhysicalKey.F5);
        await Interface.UntilAsync(() => page.Rows.IndexOf("phone") > 0);
    });

    /// <summary>A value that is open in a larger window while the table is opened again is written into the rows that the user sees.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LargeWindowKeepsTheRows() => Interface.RunAsync(static async view =>
    {
        const string word = "changed";
        var opened = new TaskCompletionSource<TableModel>(TaskCreationOptions.RunContinuationsAsynchronously);
        var requests = 0;
        var session = new SlowSession(Total) { Editor = new PlainEditor() };
        var page = await TablePage.OpenAsync(view, session, new(CatalogKind.Table, SlowSession.Table, null));
        session.Describe = () => Interlocked.Increment(ref requests) == 1 ? Task.FromResult(SlowSession.Definition(NewColumn)) : opened.Task;
        page.Press(PhysicalKey.F5);
        await Interface.UntilAsync(() => Volatile.Read(ref requests) > 1);
        page.Select(0, "name");
        page.Press(PhysicalKey.F2, RawInputModifiers.Shift);
        Interface.Find<TextBox>(await page.DialogAsync()).Text = word;
        opened.SetResult(SlowSession.Definition(NewColumn));
        await Interface.UntilAsync(() => page.Message.StartsWith("The structure of this table changed.", StringComparison.Ordinal));
        page.Click("Use this value");
        await page.ClosedAsync();
        await Assert.That(page.Text(0, "name")).IsEqualTo(word);
    });

    /// <summary>A search text that is typed while the table is being opened stays, and the search uses all of it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EarlySearchIsKept() => Interface.RunAsync(static async view =>
    {
        const string text = "smi";
        const string rest = "th";
        var opened = new TaskCompletionSource<TableModel>(TaskCreationOptions.RunContinuationsAsynchronously);
        var session = new SlowSession(Total) { Describe = () => opened.Task };
        await view.Shell.Sources.AddAsync(session, null);
        var page = new TablePage(view, (UI.Features.Tables.DataSection)view.Shell.OpenTable(session, new(CatalogKind.Table, SlowSession.Table, null), UI.Shell.SectionIds.Data)!.Current!);
        await Interface.UntilAsync(() => page.Layout.Find.Focus());
        page.Type(text);
        opened.SetResult(SlowSession.Definition());
        await page.SettleAsync();
        await Assert.That(page.Layout.Find.Text).IsEqualTo(text);
        page.Type(rest);
        await Interface.UntilAsync(() => page.Section.Arrangement.Find == text + rest);
    });

    /// <summary>Keys for a table that is still being opened say so, and work afterwards.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EarlyKeysAreExplained() => Interface.RunAsync(static async view =>
    {
        var opened = new TaskCompletionSource<TableModel>(TaskCreationOptions.RunContinuationsAsynchronously);
        var session = new SlowSession(1) { Editor = new PlainEditor(), Describe = () => opened.Task };
        await view.Shell.Sources.AddAsync(session, null);
        var page = new TablePage(view, (UI.Features.Tables.DataSection)view.Shell.OpenTable(session, new(CatalogKind.Table, SlowSession.Table, null), UI.Shell.SectionIds.Data)!.Current!);
        await Interface.UntilAsync(() => page.Grid.Focus());
        await page.SaysAsync(() => page.Press(PhysicalKey.Insert), "The rows are still loading. Try again in a moment.");
        opened.SetResult(SlowSession.Definition());
        await page.SettleAsync();
        page.Press(PhysicalKey.Insert);
        await Assert.That(page.Rows.HasChanges).IsTrue();
    });

    /// <summary>Everything that needs the values of a row says when the row is still loading.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MissingRowsAreExplained() => Interface.RunAsync(static async view =>
    {
        const string name = "name";
        const string message = "This row is still loading. Try again in a moment.";
        const string typed = "typed";
        var reading = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var session = new SlowSession(Total) { Editor = new PlainEditor() };
        var page = await TablePage.OpenAsync(view, session, new(CatalogKind.Table, SlowSession.Table, null));
        await Interface.UntilAsync(() => page.Layout.Status.Text == Everything);
        session.Wait = reading.Task;
        page.Select(Distant, name);
        await page.SaysAsync(() => page.Press(PhysicalKey.F2, RawInputModifiers.Shift), message);
        await page.SaysAsync(() => page.Section.FilterByValue(FilterOperator.Equal), message);
        page.Press(PhysicalKey.Enter, RawInputModifiers.Alt);
        await page.SaysAsync(() => page.Type(typed), message);
        await page.SaysAsync(() => page.Press(PhysicalKey.Backspace), message);
        await page.SaysAsync(() => page.Press(PhysicalKey.V, RawInputModifiers.Control), message);
        await page.SaysAsync(() => page.Press(PhysicalKey.Digit0, RawInputModifiers.Control), message);
        await page.SaysAsync(() => page.Press(PhysicalKey.F2, RawInputModifiers.Shift), message);
        reading.SetResult();
        await Interface.UntilAsync(() => page.Text(Distant, name) == $"name {Distant}" && FormShows(page, $"name {Distant}"));
        page.Press(PhysicalKey.A, RawInputModifiers.Control);
        page.Type(typed);
        page.Press(PhysicalKey.Tab);
        await Assert.That(page.Text(Distant, name)).IsEqualTo(typed);
    });

    /// <summary>The value of a row that cannot be changed is shown when the row is here, and until then a message says that it is loading.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MissingValuesAreExplained() => Interface.RunAsync(static async view =>
    {
        const string message = "This row is still loading. Try again in a moment.";
        var reading = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var session = new SlowSession(Total);
        var page = await TablePage.OpenAsync(view, session, new(CatalogKind.Table, SlowSession.Table, null));
        await Interface.UntilAsync(() => page.Layout.Status.Text == Everything);
        session.Wait = reading.Task;
        page.Select(Distant, Id);
        await page.SaysAsync(() => page.Press(PhysicalKey.Enter), message);
        await page.SaysAsync(() => page.Press(PhysicalKey.F2, RawInputModifiers.Shift), message);
        reading.SetResult();
        await Interface.UntilAsync(() => page.Text(Distant, Id) == $"{Distant}");
        page.Press(PhysicalKey.Enter);
        var dialog = await page.DialogAsync();
        await Assert.That(Interface.Find<TextBox>(dialog).Text).IsEqualTo($"{Distant}");
        page.Press(PhysicalKey.Escape);
        await page.ClosedAsync();
    });

    /// <summary>Another order keeps a search text whose search has not started, and searches for it at once.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OrderKeepsTheTypedSearch() => Interface.RunAsync(static async view =>
    {
        const string text = "name 1";
        var page = await TablePage.OpenAsync(view, new SlowSession(Total), new(CatalogKind.Table, SlowSession.Table, null));
        await Assert.That(page.Layout.Find.Focus()).IsTrue();
        page.Type(text);
        page.Section.Sort(0, true, false);
        await Assert.That(page.Layout.Find.Text).IsEqualTo(text);
        await Assert.That(page.Section.Arrangement.Find).IsEqualTo(text);
        await Assert.That(page.Section.Arrangement.Sort.Count).IsEqualTo(1);
    });

    /// <summary>A row number after the known rows is not called the last one while the source still counts them.</summary>
    /// <param name="isEditable">Whether the rows can be changed.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RowsAreCountedBeforeTheLastOneIsKnown(bool isEditable) => Interface.RunAsync(async view =>
    {
        var counted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var session = new SlowSession(Total) { Editor = isEditable ? new PlainEditor() : null, WaitCount = counted.Task };
        var page = await TablePage.OpenAsync(view, session, new(CatalogKind.Table, SlowSession.Table, null));
        var bar = Interface.Find<GridFindBar>(page.Layout.Panel);
        GoTo(page, Total);
        await Assert.That(bar.Outcome).Contains("rows are known so far. Try again in a moment.");
        counted.SetResult();
        await Interface.UntilAsync(() => page.Rows.Pages.Count == Total);
        GoTo(page, Total + 1);
        await Assert.That(bar.Outcome).IsEqualTo("The last row is 1,000.");
        await Assert.That(page.Grid.Current!.Value.Row).IsEqualTo(Total - 1);
    });

    /// <summary>A row of another table that is chosen before it is loaded is awaited.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ChoiceWaitsForItsRow() => Interface.RunAsync(static async view =>
    {
        const string name = "name";
        var table = SlowSession.Definition();
        table = table with { ForeignKeys = [new(null, [name], table.Item, [name])] };
        var reading = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var session = new SlowSession(Total) { Editor = new PlainEditor(), Describe = () => Task.FromResult(table) };
        var page = await TablePage.OpenAsync(view, session, new(CatalogKind.Table, SlowSession.Table, null));
        page.Select(0, name);
        page.Press(PhysicalKey.F4);
        var dialog = await page.DialogAsync();
        var grid = Interface.Find<ResultGrid>(dialog);
        await Interface.UntilAsync(() => grid.Source?.Count == Total);
        session.Wait = reading.Task;
        grid.Select(Distant, 1);
        Interface.Click(dialog, "Choose");
        await Assert.That(page.Shell.Dialogs.IsOpen).IsTrue();
        reading.SetResult();
        await page.ClosedAsync();
        await Interface.UntilAsync(() => page.Text(0, name) == $"name {Distant}");
    });

    /// <summary>A choice from another table keeps the text that was typed into another cell while the table was being opened.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ChoiceKeepsTheTextOfAnotherCell() => Interface.RunAsync(static async view =>
    {
        const string name = "name";
        const string key = "5000";
        const int chosen = 3;
        var table = SlowSession.Definition();
        table = table with { ForeignKeys = [new(null, [name], table.Item, [name])] };
        var opened = new TaskCompletionSource<TableModel>(TaskCreationOptions.RunContinuationsAsynchronously);
        var session = new SlowSession(Total) { Editor = new PlainEditor(), Describe = () => Task.FromResult(table) };
        var page = await TablePage.OpenAsync(view, session, new(CatalogKind.Table, SlowSession.Table, null));
        page.Select(0, name);
        page.Press(PhysicalKey.F2);
        session.Describe = () => opened.Task;
        page.Press(PhysicalKey.F4);
        page.Press(PhysicalKey.Tab);
        page.Type(key);
        opened.SetResult(table);
        var dialog = await page.DialogAsync();
        var grid = Interface.Find<ResultGrid>(dialog);
        await Interface.UntilAsync(() => grid.Source?.Loaded(chosen) is not null);
        grid.Select(chosen, 1);
        Interface.Click(dialog, "Choose");
        await page.ClosedAsync();
        await Interface.UntilAsync(() => page.Text(0, name) == $"name {chosen}");
        await Assert.That(page.Text(1, Id)).IsEqualTo(key);
    });

    /// <summary>The input, the selection and the form stay in a new row when the source has counted the rows above it.</summary>
    /// <param name="usesForm">Whether the values are typed in the form instead of the cells.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task NewRowKeepsTheKeyboard(bool usesForm) => Interface.RunAsync(async view =>
    {
        const string name = "name";
        const string key = "5000";
        const string word = "added";
        var counted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var editor = new PlainEditor();
        var page = await TablePage.OpenAsync(view, new SlowSession(Total) { Editor = editor, WaitCount = counted.Task }, new(CatalogKind.Table, SlowSession.Table, null));
        if (usesForm)
        {
            page.Press(PhysicalKey.Enter, RawInputModifiers.Alt);
        }

        page.Press(PhysicalKey.N, RawInputModifiers.Control | RawInputModifiers.Shift);
        var before = page.Grid.Current!.Value.Row;
        page.Type(key[..1]);
        await Interface.UntilAsync(() => page.Rows.Pages.Loaded(before - 1) is not null);
        await Assert.That(page.Grid.Current!.Value.Row).IsEqualTo(before).And.IsLessThan(Total);
        counted.SetResult();
        await Interface.UntilAsync(() => page.Grid.Current is { Row: Total });
        page.Type(key[1..]);
        page.Press(PhysicalKey.Tab);
        page.Type(word);
        await page.SaveAsync();
        await Interface.UntilAsync(() => !page.Section.IsChanged);
        await Assert.That(editor.Stored.Count).IsEqualTo(1);
        await Assert.That(editor.Stored[0].Original).IsNull();
        await Assert.That($"{editor.Stored[0].Values[Id]} {editor.Stored[0].Values[name]}").IsEqualTo($"{key} {word}");
    });

    /// <summary>Statistics and the search in the rows also use rows that were not visible yet.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SelectionAndSearchUseEveryRow() => Interface.RunAsync(static async view =>
    {
        var page = await TablePage.OpenAsync(view, new SlowSession(Total), new(CatalogKind.Table, SlowSession.Table, null));
        await page.CountedAsync(Total);
        await SelectAllAsync(page, "2,000 cells, sum 499,500, average 499.5, minimum 0, maximum 999");
        Find(page, "999");
        await Interface.UntilAsync(() => page.Grid.Current is { Row: Total - 1 });
    });

    /// <summary>Statistics and the search of a very large table tell that they did not read all of it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LargeTablesAreReadInPart() => Interface.RunAsync(static async view =>
    {
        var page = await TablePage.OpenAsync(view, new SlowSession(Total * Total), new(CatalogKind.Table, SlowSession.Table, null));
        await page.CountedAsync(Total * Total);
        await SelectAllAsync(page, "First 20,000 cells, sum 49,995,000, average 4,999.5, minimum 0, maximum 9,999");
        Find(page, "777777");
        await Interface.UntilAsync(() => Interface.Find<GridFindBar>(page.View).Outcome == "Not found in the loaded rows. Find in all columns searches every row.");
    });

    /// <summary>Numbers that are longer in later rows stay readable when these rows are reached.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LongerNumbersWidenTheirColumn() => Interface.RunAsync(static async view =>
    {
        const int last = 99_999_999;
        var page = await TablePage.OpenAsync(view, new SlowSession(last + 1), new(CatalogKind.Table, SlowSession.Table, null));
        await page.CountedAsync(last + 1);
        var width = page.Grid.Columns.Width(0);
        page.Grid.GoTo(last);
        await Interface.UntilAsync(() => page.Text(last, Id) == $"{last}");
        await Interface.UntilAsync(() => page.Grid.Columns.Width(0) > width);
    });

    /// <summary>Rows are ordered with the menu of a cell, which the keyboard can reach, as well as with a column name.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CellMenuHasTheColumnCommands() => Interface.RunAsync(static async view =>
    {
        var page = await TablePage.OpenAsync(view, new SlowSession(Total), new(CatalogKind.Table, SlowSession.Table, null));
        page.Select(0, Id);
        var menu = page.Grid.Menu!(new(GridTargetKind.Cell, 0, 0, page.Grid.Range));
        foreach (var item in menu)
        {
            await Assert.That((item as MenuItem)?.Header).IsNotEqualTo("View value");
        }

        var column = (MenuItem)menu[^1];
        await Assert.That(column.Header).IsEqualTo("Column");
        var sort = (MenuItem)column.Items[1]!;
        await Assert.That(sort.Header).IsEqualTo("Sort descending");
        sort.RaiseEvent(new(MenuItem.ClickEvent));
        await Interface.UntilAsync(() => page.Text(0, Id) == $"{Total - 1}");
    });

    /// <summary>Returns whether a field of the form shows a text. The form follows a moment after the rows.</summary>
    /// <param name="page">Page.</param>
    /// <param name="text">Expected text.</param>
    /// <returns><see langword="true"/> after the form was filled.</returns>
    private static bool FormShows(TablePage page, string text)
    {
        foreach (var visual in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(Interface.Find<UI.Views.Tables.RowForm>(page.Section.View)))
        {
            if (visual is TextBox box && box.Text == text)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Selects every cell with the keyboard and waits for the statistics.</summary>
    /// <param name="page">Page.</param>
    /// <param name="summary">Expected statistics.</param>
    /// <returns>Completion of the calculation.</returns>
    private static async Task SelectAllAsync(TablePage page, string summary)
    {
        page.Select(0, Id);
        page.Press(PhysicalKey.A, RawInputModifiers.Control);
        await Interface.UntilAsync(() => page.Layout.Panel.Summary.Text is { Length: > 0 } text && text != "Calculating…");
        await Assert.That(page.Layout.Panel.Summary.Text).IsEqualTo(summary);
    }

    /// <summary>Goes to a row with the find bar of the grid.</summary>
    /// <param name="page">Page.</param>
    /// <param name="number">Row number, starting with 1.</param>
    private static void GoTo(TablePage page, int number)
    {
        page.Press(PhysicalKey.G, RawInputModifiers.Control);
        page.Type($"{number}");
        page.Press(PhysicalKey.Enter);
    }

    /// <summary>Searches with the find bar of the grid.</summary>
    /// <param name="page">Page.</param>
    /// <param name="text">Text to find.</param>
    private static void Find(TablePage page, string text)
    {
        page.Press(PhysicalKey.F, RawInputModifiers.Control);
        page.Type(text);
        page.Press(PhysicalKey.Enter);
    }
}
