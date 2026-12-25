// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Tables;

namespace ReactiveDB.UI.Tests.Features.Tables;

/// <summary>Checks how rows are changed with the keyboard and stored.</summary>
public sealed class TableEditingTests
{
    /// <summary>Column of the names.</summary>
    private const string Name = "name";

    /// <summary>Column of the quantity.</summary>
    private const string Quantity = "quantity";

    /// <summary>Column that refers to another table.</summary>
    private const string Kind = "kind_id";

    /// <summary>Name of the table.</summary>
    private const string Table = "items";

    /// <summary>Third row or column.</summary>
    private const int Third = 2;

    /// <summary>Fourth row.</summary>
    private const int Fourth = 3;

    /// <summary>Fifth row.</summary>
    private const int Fifth = 4;

    /// <summary>Tables with a foreign key.</summary>
    private const string Shop = """
        CREATE TABLE kinds (id INTEGER PRIMARY KEY, title VARCHAR);
        INSERT INTO kinds VALUES (1, 'Fruit'), (2, 'Tool');
        CREATE TABLE items (id INTEGER PRIMARY KEY, name VARCHAR NOT NULL, quantity INTEGER, sold BOOLEAN, kind_id INTEGER REFERENCES kinds(id));
        INSERT INTO items VALUES (1, 'Apple', 5, TRUE, 1), (2, 'Hammer', 1, FALSE, 2), (3, 'Pear', NULL, NULL, 1);
        """;

    /// <summary>Typing replaces a value, Enter and Tab store it, Escape keeps the old one, and Space changes a yes or no value.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EditsWithTheKeyboard() => TablePage.RunAsync(Shop, Table, static async page =>
    {
        page.Select(0, Name);
        page.Type("G");
        page.Type("rape");
        page.Press(PhysicalKey.Tab);
        await Assert.That(page.Grid.Current).IsEqualTo((0, Third));
        page.Press(PhysicalKey.F2);
        page.Press(PhysicalKey.A, RawInputModifiers.Control);
        page.Type("12");
        page.Press(PhysicalKey.Enter);
        await Assert.That(page.Grid.Current).IsEqualTo((1, Third));
        page.Type("7");
        page.Press(PhysicalKey.Escape);
        page.Press(PhysicalKey.ArrowRight);
        page.Type(" ");
        await Assert.That(page.Text(0, Name)).IsEqualTo("Grape");
        await Assert.That(page.Text(0, Quantity)).IsEqualTo("12");
        await Assert.That(page.Text(1, Quantity)).IsEqualTo("1");
        await Assert.That(page.Text(1, "sold")).IsEqualTo("true");
        await Assert.That(page.Section.IsChanged).IsTrue();
        await Interface.UntilAsync(() => page.Edits.IsVisible);
        await Assert.That(page.Edits.Text).IsEqualTo("2 unsaved rows: 2 changed");
        await Assert.That(page.Problems()).IsEmpty();
        await page.SaveAsync();
        await Assert.That(page.Section.IsChanged).IsFalse();
        await Assert.That(await page.ReadAsync("SELECT name || quantity FROM items ORDER BY id")).IsEqualTo("Grape12 Hammer1 ");
        await Assert.That(page.Message).IsEqualTo("Saved 2 changes of items.");
    });

    /// <summary>Tab takes the marked entry of an open list, and the keyboard goes on in the next cell.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ContinuesAfterAList() => TablePage.RunAsync(Shop, Table, static async page =>
    {
        page.Select(Third, "sold");
        page.Press(PhysicalKey.F4);
        await Interface.UntilAsync(() => page.Grid.Editor is ValueInput { IsOpen: true });

        // The arrow keys give the keyboard to an entry, which is not inside the input.
        await Assert.That(Interface.Find<ComboBoxItem>(TopLevel.GetTopLevel(page.View)!).Focus()).IsTrue();
        await Assert.That(page.Grid.Editor!.IsKeyboardFocusWithin).IsFalse();
        page.Press(PhysicalKey.Tab);
        await Assert.That(page.Text(Third, "sold")).IsEqualTo("true");
        await Assert.That(page.Grid.Current).IsEqualTo((Third, Fifth));
        await Assert.That(Interface.Focused(page.View)).IsSameReferenceAs(page.Grid);
    });

    /// <summary>A wrong value stays in the cell with its reason, and nothing is stored until it is corrected.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ExplainsWrongValues() => TablePage.RunAsync(Shop, Table, static async page =>
    {
        page.Select(1, Quantity);
        page.Type("many");
        page.Press(PhysicalKey.Enter);
        page.Select(0, Name);
        await page.SaveAsync();
        await Assert.That(page.Section.IsChanged).IsTrue();
        await Assert.That(page.Grid.Current).IsEqualTo((1, Third));
        await Interface.UntilAsync(() => page.Edits.Error.Length != 0);
        await Assert.That(page.Problems()).IsEmpty();
        page.Press(PhysicalKey.Z, RawInputModifiers.Control);
        await Assert.That(page.Text(1, Quantity)).IsEqualTo("1");
        await Assert.That(page.Section.IsChanged).IsFalse();
        page.Press(PhysicalKey.Y, RawInputModifiers.Control);
        await Assert.That(page.Section.IsChanged).IsTrue();
    });

    /// <summary>The form explains a wrong value below its field, so the bar above does not repeat it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task WrongValueIsExplainedOnce() => TablePage.RunAsync(Shop, Table, static async page =>
    {
        page.Select(1, Quantity);
        page.Type("many");
        page.Press(PhysicalKey.Enter);
        page.Select(0, Name);
        page.Select(1, Quantity);
        await Interface.UntilAsync(() => page.Edits.Error.Length != 0);
        page.Press(PhysicalKey.Enter, RawInputModifiers.Alt);
        await Assert.That(page.Section.ShowsForm).IsTrue();
        await Assert.That(page.Edits.Error).IsEmpty();
        page.Press(PhysicalKey.Enter, RawInputModifiers.Alt);
        await Interface.UntilAsync(() => page.Edits.Error.Length != 0);
    });

    /// <summary>A new row starts at the first value that nobody else finds, Tab skips cells that keep their value, and an untouched last row is not stored.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FillsNewRowsWithTab() => TablePage.RunAsync(
        "CREATE SEQUENCE numbers; CREATE TABLE items (id INTEGER PRIMARY KEY DEFAULT nextval('numbers'), name VARCHAR NOT NULL, quantity INTEGER, sold BOOLEAN);",
        Table,
        static async page =>
        {
            page.Section.AddRow();
            await Assert.That(page.Grid.Current).IsEqualTo((0, 1));
            page.Type("Apple");
            page.Press(PhysicalKey.Tab);
            page.Press(PhysicalKey.Tab);
            await Assert.That(page.Grid.Current).IsEqualTo((0, Fourth));
            page.Press(PhysicalKey.Tab, RawInputModifiers.Shift);
            await Assert.That(page.Grid.Current).IsEqualTo((0, Third));
            page.Press(PhysicalKey.Tab);
            page.Type("true");
            page.Press(PhysicalKey.Tab);
            await Assert.That(page.Grid.Current).IsEqualTo((1, 1));
            page.Type("Pear");
            page.Press(PhysicalKey.Tab);
            page.Press(PhysicalKey.Tab);
            page.Type("false");
            page.Press(PhysicalKey.Tab);
            await Assert.That(page.Grid.Current).IsEqualTo((Third, 1));
            await page.SaveAsync();
            await Assert.That(page.Section.IsChanged).IsFalse().Because(page.Edits.Error);
            await Assert.That(await page.ReadAsync("SELECT id || name FROM items WHERE sold IS NOT NULL ORDER BY id")).IsEqualTo("1Apple 2Pear");

            // The empty row that was offered is gone, and the one beside it was not chosen.
            await Assert.That(page.Grid.Current).IsNull();
            page.Select(1, Name);
            await page.Shell.Commands.RunAsync("rows-duplicate");
            await Assert.That(page.Message).IsEqualTo("Copied the row to the end.");
        });

    /// <summary>A click on the button for the changes stores them, and the keyboard returns to the rows. Shift+F2 opens a long text.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EditsLongTextAndSavesWithTheMouse() => TablePage.RunAsync(Shop, Table, static async page =>
    {
        page.Select(1, Name);
        page.Press(PhysicalKey.F2, RawInputModifiers.Shift);
        var dialog = await page.DialogAsync();
        await Assert.That(string.Join('\n', LayoutCheck.Problems(dialog))).IsEmpty();
        Interface.Find<TextBox>(dialog).Text = "Claw\nhammer";
        page.Click("Use this value");
        await page.ClosedAsync();
        await Interface.UntilAsync(() => page.Edits.IsVisible);
        page.Click("Save 1 change");
        await Interface.UntilAsync(() => page.Section.Saver is { IsSaving: false } && !page.Section.IsChanged);
        await Assert.That(await page.ReadAsync("SELECT name FROM items WHERE id = 2")).IsEqualTo("Claw\nhammer");
        await Assert.That(Interface.Focused(page.View)).IsSameReferenceAs(page.Grid);
    });

    /// <summary>Rows can be added one after another, copied and deleted, and a broken rule leads to its row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task AddsCopiesAndDeletesRows() => TablePage.RunAsync(Shop, Table, static async page =>
    {
        page.Select(0, Name);
        page.Press(PhysicalKey.Insert);
        await Assert.That(page.Grid.Current).IsEqualTo((Fourth, 0));
        page.Type("4");
        page.Press(PhysicalKey.Tab);
        page.Type("Saw");
        page.Press(PhysicalKey.Tab);
        page.Type("3");
        page.Press(PhysicalKey.Enter);
        page.Select(0, Name);
        page.Press(PhysicalKey.D, RawInputModifiers.Control | RawInputModifiers.Shift);
        await Assert.That(page.Grid.Current).IsEqualTo((Fifth, 0));
        page.Type("2");
        page.Press(PhysicalKey.Enter);
        page.Select(Third, Name);
        page.Press(PhysicalKey.Delete, RawInputModifiers.Control);
        await Interface.UntilAsync(() => page.Edits.IsVisible);
        await Assert.That(page.Edits.Text).IsEqualTo("3 unsaved rows: 2 new, 1 to delete");
        await page.SaveAsync();
        await Assert.That(page.Section.IsChanged).IsTrue();
        await Assert.That(page.Grid.Current!.Value.Row).IsEqualTo(Fifth);
        page.Select(Fifth, "id");
        page.Type("5");
        page.Press(PhysicalKey.Enter);
        await page.SaveAsync();
        await Assert.That(await page.ReadAsync("SELECT id || name FROM items ORDER BY id")).IsEqualTo("1Apple 2Hammer 4Saw 5Apple");
        await Assert.That(page.Texts("id")).IsEqualTo("1 2 4 5");
    });

    /// <summary>Cells from a spreadsheet are written from the current cell on, further lines become rows, and a value can be filled down.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PastesAndFills() => TablePage.RunAsync(Shop, Table, static async page =>
    {
        var clipboard = TopLevel.GetTopLevel(page.View)!.Clipboard!;
        await clipboard.SetTextAsync("Plum\t8\nCherry\t9\r\n");
        page.Select(Third, Name);
        page.Press(PhysicalKey.V, RawInputModifiers.Control);
        await Interface.UntilAsync(() => page.Rows.Rows.Count == Fourth + 1);
        await Assert.That(page.Texts(Name)).IsEqualTo("Apple Hammer Plum Cherry");
        await Assert.That(page.Texts(Quantity)).IsEqualTo("5 1 8 9");
        page.Select(Fourth, "id");
        page.Type("4");
        page.Press(PhysicalKey.Enter);
        page.Select(1, Kind);
        page.Press(PhysicalKey.ArrowDown, RawInputModifiers.Shift);
        page.Press(PhysicalKey.ArrowDown, RawInputModifiers.Shift);
        page.Press(PhysicalKey.D, RawInputModifiers.Control);
        await Interface.UntilAsync(() => page.Text(Fourth, Kind) == "2");
        await Assert.That(page.Texts(Kind)).IsEqualTo("1 2 2 2");
        page.Select(1, Quantity);
        page.Press(PhysicalKey.ArrowDown, RawInputModifiers.Shift);
        page.Press(PhysicalKey.Delete);
        await Interface.UntilAsync(() => page.Text(Third, Quantity) != "8");
        await clipboard.SetTextAsync("77");
        page.Press(PhysicalKey.V, RawInputModifiers.Control);
        await Interface.UntilAsync(() => page.Text(Third, Quantity) == "77");
        await page.SaveAsync();
        await Assert.That(await page.ReadAsync("SELECT quantity || '/' || kind_id FROM items ORDER BY id")).IsEqualTo("5/1 77/2 77/2 9/2");
    });

    /// <summary>Rows that somebody else changed are shown with all three versions, and the user decides.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ResolvesConflicts() => TablePage.RunAsync(Shop, Table, static async page =>
    {
        page.Select(0, Quantity);
        page.Type("6");
        page.Press(PhysicalKey.Enter);
        page.Type("2");
        page.Press(PhysicalKey.Enter);
        _ = await page.Section.Session.ExecuteAsync("UPDATE items SET quantity = 100 + id WHERE id < 3", CancellationToken.None);
        page.Press(PhysicalKey.S, RawInputModifiers.Control);
        var dialog = await page.DialogAsync();
        await Assert.That(string.Join('\n', LayoutCheck.Problems(dialog))).IsEmpty();
        _ = Interface.Find<TextBlock>(dialog, static text => text.Text == "101");
        page.Press(PhysicalKey.ArrowDown);
        page.Click("Next row");
        page.Click("Continue saving");
        await page.ClosedAsync();
        await Interface.UntilAsync(() => page.Section.Saver is { IsSaving: false });
        await page.SettleAsync();
        await Assert.That(await page.ReadAsync("SELECT quantity FROM items ORDER BY id")).IsEqualTo("6 102 ");
        await Assert.That(page.Section.IsChanged).IsFalse();
        await Assert.That(page.Layout.Notice.IsVisible).IsFalse();
    });

    /// <summary>The question about a row that somebody else changed opens while the user continues elsewhere. Keys that are not meant for it decide nothing.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LateConflictKeepsTheChange() => TablePage.RunAsync(Shop, Table, static async page =>
    {
        page.Select(0, Quantity);
        page.Type("6");
        page.Press(PhysicalKey.Enter);
        _ = await page.Section.Session.ExecuteAsync("UPDATE items SET quantity = 101 WHERE id = 1", CancellationToken.None);
        using var typing = Interface.ContinueDuring(page.Shell, "Save ");
        page.Press(PhysicalKey.S, RawInputModifiers.Control);
        _ = await page.DialogAsync();
        page.Press(PhysicalKey.Enter);
        page.Press(PhysicalKey.Space);
        await Assert.That((page.Shell.Dialogs.IsOpen, page.Section.IsChanged)).IsEqualTo((true, true));
        page.Repeat(PhysicalKey.Escape, 1 + 1);
        await page.ClosedAsync();
        await Interface.UntilAsync(() => page.Section.Saver is { IsSaving: false });
        await Assert.That(page.Text(0, Quantity)).IsEqualTo("6");
        await Assert.That(await page.ReadAsync("SELECT quantity FROM items WHERE id = 1")).IsEqualTo("101");
    });

    /// <summary>When one side deleted the row, the choices say what happens to the row and not to its values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task NamesTheChoicesForDeletedRows() => TablePage.RunAsync(Shop, Table, static async page =>
    {
        page.Select(0, Quantity);
        page.Press(PhysicalKey.Delete, RawInputModifiers.Control);
        page.Select(1, Quantity);
        page.Type("2");
        page.Press(PhysicalKey.Enter);
        _ = await page.Section.Session.ExecuteAsync("UPDATE items SET quantity = 100 WHERE id = 1; DELETE FROM items WHERE id = 2", CancellationToken.None);
        page.Press(PhysicalKey.S, RawInputModifiers.Control);
        var dialog = await page.DialogAsync();
        await Assert.That(Choices()).IsEqualTo("Keep the row|Delete the row anyway");
        page.Press(PhysicalKey.ArrowDown);
        page.Click("Next row");
        await Assert.That(Choices()).IsEqualTo("Leave the row deleted and drop my change|Add the row again with my values");
        page.Click("Continue saving");
        await page.ClosedAsync();
        await Interface.UntilAsync(() => page.Section.Saver is { IsSaving: false });
        await Assert.That(await page.ReadAsync("SELECT id FROM items ORDER BY id")).IsEqualTo("3");

        string Choices()
        {
            var names = new List<string>();
            foreach (var visual in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dialog))
            {
                if (visual is RadioButton button)
                {
                    names.Add(Avalonia.Automation.AutomationProperties.GetName(button) ?? string.Empty);
                }
            }

            return string.Join('|', names);
        }
    });

    /// <summary>A change that somebody makes while a save waits for a decision is announced when the save is given up.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task AnnouncesChangesDuringASave() => TablePage.RunAsync(Shop, Table, static async page =>
    {
        const string change = "UPDATE items SET quantity = quantity + 100 WHERE id = 1";
        page.Select(0, Quantity);
        page.Type("6");
        page.Press(PhysicalKey.Enter);
        _ = await page.Section.Session.ExecuteAsync(change, CancellationToken.None);
        await Interface.UntilAsync(() => page.Layout.Notice.IsVisible);
        page.Click("Close this notice");
        await Assert.That(page.Layout.Notice.IsVisible).IsFalse();
        page.Press(PhysicalKey.S, RawInputModifiers.Control);
        _ = await page.DialogAsync();
        _ = await page.Section.Session.ExecuteAsync(change, CancellationToken.None);
        page.Press(PhysicalKey.Escape);
        await page.ClosedAsync();
        await Interface.UntilAsync(() => page.Layout.Notice.IsVisible);
        await Assert.That(page.Section.IsChanged).IsTrue();
    });

    /// <summary>Closing asks about unsaved changes and can save them.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task AsksBeforeClosing() => TablePage.RunAsync(Shop, Table, static async page =>
    {
        page.Select(0, Name);
        page.Type("Fig");
        var current = page.Shell.Pages.Current!;
        var closing = page.Shell.Pages.CloseAsync(current);
        var dialog = await page.DialogAsync();
        await Assert.That(string.Join('\n', LayoutCheck.Problems(dialog))).IsEmpty();
        page.Press(PhysicalKey.Escape);
        await Assert.That(await closing).IsFalse();
        closing = page.Shell.Pages.CloseAsync(current);
        _ = await page.DialogAsync();
        page.Click("Save");
        await Assert.That(await closing).IsTrue();
        await Assert.That(await page.ReadAsync("SELECT name FROM items WHERE id = 1")).IsEqualTo("Fig");
    });

    /// <summary>A foreign key offers the rows of the other table, which can be searched.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LooksUpForeignKeys() => TablePage.RunAsync(Shop, Table, static async page =>
    {
        page.Select(0, Kind);
        page.Press(PhysicalKey.F4);
        var dialog = await page.DialogAsync();
        var grid = Interface.Find<ResultGrid>(dialog);
        await Interface.UntilAsync(() => grid.Source?.Count == 1 + 1);
        await Assert.That(string.Join('\n', LayoutCheck.Problems(dialog))).IsEmpty();
        page.Type("tool");
        await Interface.UntilAsync(() => grid.Source?.Count == 1);
        page.Press(PhysicalKey.ArrowDown);
        page.Press(PhysicalKey.Enter);
        await page.ClosedAsync();
        await Interface.UntilAsync(() => page.Text(0, Kind) == "2");
    });

    /// <summary>The statements of the changes can be read before they are saved, and every change can be discarded.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PreviewsAndDiscards() => TablePage.RunAsync(Shop, Table, static async page =>
    {
        page.Select(0, Name);
        page.Type("Fig");
        page.Press(PhysicalKey.Enter);
        await Interface.UntilAsync(() => page.Edits.IsVisible);
        page.Click("Preview SQL");
        var dialog = await page.DialogAsync();
        await Assert.That(Interface.Find<TextBox>(dialog).Text).Contains("Fig");
        page.Press(PhysicalKey.Escape);
        await page.ClosedAsync();
        page.Click("Discard");
        _ = await page.DialogAsync();
        Interface.Click(Interface.Find<Button>(Interface.Find<DialogLayer>(page.View), static button => Interface.NameOf(button) == "Discard"));
        await page.ClosedAsync();
        await Interface.UntilAsync(() => !page.Section.IsChanged);
        await Assert.That(page.Text(0, Name)).IsEqualTo("Apple");
        await Assert.That(page.Edits.IsVisible).IsFalse();
    });

    /// <summary>An empty table explains how to start, and rows can be typed one after another.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task StartsWithAnEmptyTable() => TablePage.RunAsync("CREATE TABLE notes (id INTEGER PRIMARY KEY, body VARCHAR);", "notes", static async page =>
    {
        await Assert.That(page.Layout.Note).IsEqualTo("notes has no rows.");
        await Assert.That(page.Problems()).IsEmpty();
        page.Press(PhysicalKey.Insert);
        page.Type("1");
        page.Press(PhysicalKey.Tab);
        page.Type("one");
        page.Press(PhysicalKey.Tab);
        await Assert.That(page.Grid.Current).IsEqualTo((1, 0));
        page.Type("2");
        page.Press(PhysicalKey.Tab);
        page.Type("two");
        await page.SaveAsync();
        await Assert.That(await page.ReadAsync("SELECT id || body FROM notes ORDER BY id")).IsEqualTo("1one 2two");
        await Assert.That(page.Layout.Note).IsEmpty();
    });

    /// <summary>Rows of every kind of relational source can be opened, ordered, filtered, changed and stored.</summary>
    /// <param name="adapter">Source.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    public async Task EditsEveryServer(string adapter)
    {
        await using var scope = await Servers.OpenAsync(adapter);
        _ = await scope.Session.ExecuteAsync(
            "CREATE TABLE items (id INTEGER PRIMARY KEY, name VARCHAR(40) NOT NULL, quantity INTEGER, price DECIMAL(10,2), made DATE)",
            CancellationToken.None);
        _ = await scope.Session.ExecuteAsync(
            "INSERT INTO items VALUES (1, 'Apple', 5, 1.50, '2024-01-02'), (2, 'Hammer', 1, 12.00, NULL), (3, 'Pear', NULL, NULL, '2024-03-04')",
            CancellationToken.None);
        var session = await scope.AnotherAsync();
        await Interface.RunAsync(async view =>
        {
            var schema = scope.Dialect == ProviderDialect.Sqlite ? "main" : scope.Schema;
            var page = await TablePage.OpenAsync(view, session, new(CatalogKind.Table, Table, schema));
            await Assert.That(page.Texts(Name)).IsEqualTo("Apple Hammer Pear");
            page.ClickHeader(Name);
            page.ClickHeader(Name);
            await page.SettleAsync();
            await Assert.That(page.Texts(Name)).IsEqualTo("Pear Hammer Apple");
            page.Select(1, "made");
            page.Section.FilterByValue(UI.Data.Schema.FilterOperator.NotEqual);
            await page.SettleAsync();
            await Assert.That(page.Texts(Name)).IsEqualTo("Pear Apple");
            page.Select(1, "price");
            page.Type("2.75");
            page.Press(PhysicalKey.Tab);
            page.Type("2024-05-06");
            page.Press(PhysicalKey.Enter);
            await page.SaveAsync();
            await Assert.That(page.Message).IsEqualTo("Saved 1 change of items.");
            page.Section.ShowAll();
            await page.SettleAsync();
            await Assert.That(page.Text(0, "price")).IsEqualTo("2.75");
            await Assert.That(page.Text(0, "made")).Contains("2024-05-06");
        });
    }
}
