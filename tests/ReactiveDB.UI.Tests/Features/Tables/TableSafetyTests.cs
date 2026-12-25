// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.VisualTree;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Tables;

namespace ReactiveDB.UI.Tests.Features.Tables;

/// <summary>Tests that changes reach the row that the user meant, whatever happens to the other rows meanwhile.</summary>
[NotInParallel]
public sealed class TableSafetyTests
{
    /// <summary>Time in which an automatic refresh would happen, in milliseconds.</summary>
    private const int Pause = 1500;

    /// <summary>Name of the table.</summary>
    private const string Table = "items";

    /// <summary>Column with a text.</summary>
    private const string Name = "name";

    /// <summary>Column that refers to another table.</summary>
    private const string Kind = "kind_id";

    /// <summary>Adds a row before all others.</summary>
    private const string Earlier = "INSERT INTO items VALUES (1, 'New', 1)";

    /// <summary>Every row in the order of the key.</summary>
    private const string Everything = "SELECT id || name || kind_id FROM items ORDER BY id";

    /// <summary>Rows after the first item was renamed below the new one.</summary>
    private const string Renamed = "1New1 2Pear1 3Hammer1";

    /// <summary>Tables with a foreign key.</summary>
    private const string Shop = """
        CREATE TABLE kinds (id INTEGER PRIMARY KEY, title VARCHAR);
        INSERT INTO kinds VALUES (1, 'Fruit'), (2, 'Tool');
        CREATE TABLE items (id INTEGER PRIMARY KEY, name VARCHAR NOT NULL, kind_id INTEGER REFERENCES kinds(id));
        INSERT INTO items VALUES (2, 'Apple', 1), (3, 'Hammer', 1);
        """;

    /// <summary>A new row without a required value is not saved, and its cell says what is missing.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ExplainsMissingValues() => TablePage.RunAsync(Shop, Table, static async page =>
    {
        page.Press(PhysicalKey.Insert);
        page.Type("4");
        page.Press(PhysicalKey.Enter);
        await Assert.That(page.Edits.Error).IsEmpty();
        await page.SaveAsync();
        await Assert.That(page.Grid.Current).IsEqualTo((1 + 1, 1));
        await Interface.UntilAsync(() => page.Edits.Error.Length != 0);
        await Assert.That(page.Edits.Error).IsEqualTo("'name' needs a value.");
        page.Type("Saw");
        page.Press(PhysicalKey.Enter);
        await Assert.That(page.Edits.Error).IsEmpty();
        await page.SaveAsync();
        await Assert.That(page.Section.IsChanged).IsFalse().Because(page.Message);
    });

    /// <summary>The buttons for the changes appear below the rows. They hide neither the new row nor each other with their tooltips.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ChangeButtonsHideNothing() => TablePage.RunAsync($"{Shop} INSERT INTO items SELECT range + 10, 'More', 1 FROM range(100);", Table, static async page =>
    {
        page.Press(PhysicalKey.Insert);
        await Interface.UntilAsync(() => page.Edits.IsVisible);
        await page.SettleAsync();
        await Assert.That(page.Grid.VisibleRows.Last).IsGreaterThanOrEqualTo(page.Grid.Current!.Value.Row);
        await Assert.That(page.Grid.Top(page.Grid.Current.Value.Row) + page.Grid.RowHeight).IsLessThanOrEqualTo(page.Grid.Bounds.Height + 1);
        var button = Interface.Find<Button>(page.View, static button => Interface.NameOf(button) == "Discard" && button.IsEffectivelyVisible);
        ToolTip.SetIsOpen(button, true);
        await Interface.UntilAsync(() => Tip(button) is { Width: > 0 });
        await Assert.That(Tip(button)!.Value.Bottom).IsLessThanOrEqualTo(button.TranslatePoint(default, TopLevel.GetTopLevel(button)!)!.Value.Y + 1);

        static Rect? Tip(Button button)
        {
            var window = TopLevel.GetTopLevel(button)!;
            foreach (var visual in window.GetVisualDescendants())
            {
                if (visual is ToolTip { IsVisible: true } tip)
                {
                    return new(tip.TranslatePoint(default, window)!.Value, tip.Bounds.Size);
                }
            }

            return null;
        }
    });

    /// <summary>Text that is still being typed in the form belongs to its row, also when a refresh moves the rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FormKeepsTypedTextInItsRow() => TablePage.RunAsync(Shop, Table, static async page =>
    {
        page.Select(0, Name);
        page.Press(PhysicalKey.Enter, RawInputModifiers.Alt);
        page.Press(PhysicalKey.A, RawInputModifiers.Control);
        page.Type("Pear");
        _ = await page.Section.Session.ExecuteAsync(Earlier, CancellationToken.None);
        page.Press(PhysicalKey.F5);
        await Interface.UntilAsync(() => page.Rows.Rows.Count == 3);
        await page.SettleAsync();
        await page.SaveAsync();
        await Assert.That(await page.ReadAsync(Everything)).IsEqualTo(Renamed);
    });

    /// <summary>The End key goes behind a text that is selected because its cell was opened.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EndGoesBehindTheText() => TablePage.RunAsync(Shop, Table, static async page =>
    {
        page.Select(0, Name);
        page.Press(PhysicalKey.F2);
        page.Press(PhysicalKey.End);
        page.Type("s");
        page.Press(PhysicalKey.Enter);
        await Assert.That(page.Text(0, Name)).IsEqualTo("Apples");
    });

    /// <summary>A value that is open in a larger window is written into its row, although the rows are read again automatically.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LargeWindowKeepsItsRow() => TablePage.RunAsync(Shop, Table, static async page =>
    {
        page.Section.RefreshAutomatically(true);
        page.Select(0, Name);
        page.Press(PhysicalKey.F2, RawInputModifiers.Shift);
        var dialog = await page.DialogAsync();
        Interface.Find<TextBox>(dialog).Text = "Pear";
        _ = await page.Section.Session.ExecuteAsync(Earlier, CancellationToken.None);
        await Task.Delay(Pause);
        page.Click("Use this value");
        await page.ClosedAsync();
        await page.SaveAsync();
        await Assert.That(await page.ReadAsync(Everything)).IsEqualTo(Renamed);
    });

    /// <summary>Text that is typed into a cell while a refresh is still running belongs to the row that the user saw.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CellKeepsItsRow() => TablePage.RunAsync(Shop, Table, static async page =>
    {
        page.Select(0, Name);
        _ = await page.Section.Session.ExecuteAsync(Earlier, CancellationToken.None);
        page.Press(PhysicalKey.F2);
        page.Press(PhysicalKey.A, RawInputModifiers.Control);
        page.Type("Pear");

        // F5 stores the text first, so this stands for a refresh that started before the text was typed.
        page.Rows.Pages.Refresh();
        await Interface.UntilAsync(() => page.Rows.Rows.Count == 3);
        await page.SettleAsync();
        page.Press(PhysicalKey.Enter);
        await page.SaveAsync();
        await Assert.That(await page.ReadAsync(Everything)).IsEqualTo(Renamed);
    });

    /// <summary>Rows that are not in memory can be pasted into and saved at once.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SavingWaitsForPastedRows() => TablePage.RunAsync(
        "CREATE TABLE items (id INTEGER PRIMARY KEY, name VARCHAR); INSERT INTO items SELECT g.value, 'old' FROM generate_series(1, 5000) AS g(value);",
        Table,
        static async page =>
        {
            const int Row = 2500;
            page.Select(Row, Name);
            await TopLevel.GetTopLevel(page.View)!.Clipboard!.SetTextAsync("new\nnew\nnew");
            page.Press(PhysicalKey.V, RawInputModifiers.Control);
            page.Press(PhysicalKey.S, RawInputModifiers.Control);
            await Interface.UntilAsync(() => page.Message.StartsWith("Saved", StringComparison.Ordinal) && !page.Section.IsChanged);
            await Assert.That(await page.ReadAsync("SELECT count(*) FROM items WHERE name = 'new'")).IsEqualTo("3");
        });

    /// <summary>A change that still reads its rows is saved by a key that was pressed in the meantime.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RunningChangeIsSaved() => TablePage.RunAsync(Shop, Table, static async page =>
    {
        var reading = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var change = ChangeAsync(page, reading.Task);
        page.Press(PhysicalKey.S, RawInputModifiers.Control);
        reading.SetResult();
        await change;
        await Interface.UntilAsync(() => page.Message.StartsWith("Saved", StringComparison.Ordinal) && !page.Section.IsChanged);
        await Assert.That(await page.ReadAsync(Everything)).IsEqualTo("2Pear1 3Hammer1");
    });

    /// <summary>A paste whose text arrives late does not go into another row that has taken the place of the chosen one.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PasteDoesNotReachAnotherRow() => TablePage.RunAsync(Shop, Table, static async page =>
    {
        var text = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        await TopLevel.GetTopLevel(page.View)!.Clipboard!.SetDataAsync(new LateText(text.Task));
        page.Select(0, Name);
        page.Press(PhysicalKey.V, RawInputModifiers.Control);
        await Assert.That(page.Rows.IsChanging).IsTrue();
        _ = await page.Section.Session.ExecuteAsync(Earlier, CancellationToken.None);
        page.Press(PhysicalKey.F5);
        await Interface.UntilAsync(() => page.Text(0, Name) == "New");
        text.SetResult("Pear");
        await Interface.UntilAsync(() => !page.Rows.IsChanging);
        await Assert.That(page.Message).IsEqualTo("Other rows are shown now. Select the cell and paste again.");
        await Assert.That(page.Rows.HasChanges).IsFalse();
    });

    /// <summary>A page asks before it closes while a change still reads its rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RunningChangeIsNotLost() => TablePage.RunAsync(Shop, Table, static async page =>
    {
        var reading = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var change = ChangeAsync(page, reading.Task);
        var closing = page.Section.CanCloseAsync().AsTask();
        Interface.Click(await page.DialogAsync(), "Cancel");
        await Assert.That(await closing).IsFalse();
        reading.SetResult();
        await change;
        await Assert.That(page.Text(0, Name)).IsEqualTo("Pear");
    });

    /// <summary>Enter chooses from the rows that contain the typed text, however fast it follows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LookupUsesTheTypedText() => TablePage.RunAsync(Shop, Table, static async page =>
    {
        page.Select(0, Kind);
        page.Press(PhysicalKey.F2);
        page.Press(PhysicalKey.F4);
        var dialog = await page.DialogAsync();
        var grid = Interface.Find<ResultGrid>(dialog);
        await Interface.UntilAsync(() => grid.Source?.Count == 1 + 1);
        page.Type("tool");
        page.Press(PhysicalKey.Enter);
        await page.ClosedAsync();
        await Assert.That(page.Text(0, Kind)).IsEqualTo("2");
    });

    /// <summary>The form of a condition closes when its condition is removed elsewhere.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ConditionFormFollowsTheConditions() => TablePage.RunAsync(Shop, Table, static async page =>
    {
        page.Select(1, Name);
        page.Section.FilterByValue(FilterOperator.Equal);
        await page.SettleAsync();
        page.Click("name is Hammer");
        page.Section.ShowAll();
        await page.SettleAsync();
        await Assert.That(Interface.Find<FilterBar>(page.Section.View).IsVisible).IsFalse();
    });

    /// <summary>Starts to change the first name, as a paste does whose rows are not in memory.</summary>
    /// <param name="page">Page.</param>
    /// <param name="reading">Completes when the rows were read.</param>
    /// <returns>Completion of the change.</returns>
    private static Task ChangeAsync(TablePage page, Task reading)
    {
        page.Select(0, Name);
        return page.Section.ChangeAsync(async actions =>
        {
            await reading;
            await actions.SetAsync("Pear");
        });
    }
}
