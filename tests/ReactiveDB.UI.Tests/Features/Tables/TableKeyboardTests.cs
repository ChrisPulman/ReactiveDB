// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Views;
using static ReactiveDB.UI.Tests.Features.Tables.ShopRows;

namespace ReactiveDB.UI.Tests.Features.Tables;

/// <summary>Tests that the keyboard and typed text stay when a part of the table page is shown again.</summary>
[NotInParallel]
public sealed class TableKeyboardTests
{
    /// <summary>Adds a column.</summary>
    private const string NewColumn = "ALTER TABLE items ADD COLUMN note VARCHAR";

    /// <summary>The added column.</summary>
    private const string Note = "note";

    /// <summary>Rows of a table with many pages.</summary>
    private const int Total = 100_000;

    /// <summary>Row whose page is only read when somebody looks at it.</summary>
    private const int Distant = 50_010;

    /// <summary>Button that removes the condition for the first kind.</summary>
    private const string RemoveKind = "Remove the condition kind_id is 1";

    /// <summary>The form of a row stays open with its field after the table received another column.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OtherStructureKeepsTheForm() => RunAsync(static async (page, session) =>
    {
        page.Select(1, Name);
        page.Press(PhysicalKey.Enter, RawInputModifiers.Alt);
        await Interface.UntilAsync(() => page.Layout.Form.IsKeyboardFocusWithin);
        _ = await session.ExecuteAsync(NewColumn, CancellationToken.None);
        page.Press(PhysicalKey.F5);
        await Interface.UntilAsync(() => page.Rows.IndexOf(Note) >= 0 && page.Layout.Form.IsKeyboardFocusWithin);
        await ShownAsync(page, Rows);
        var field = (TextBox)Interface.Focused(page.View)!;
        await Assert.That(Avalonia.Automation.AutomationProperties.GetName(field)).IsEqualTo(Name);
        await Assert.That(field.Text).IsEqualTo("Hammer");
        page.Press(PhysicalKey.A, RawInputModifiers.Control);
        page.Type("Mallet");
        await page.SaveAsync();
        await Assert.That(await page.ReadAsync(Everything)).IsEqualTo("2Apple 3Mallet 5Nail");
    });

    /// <summary>A condition that is being typed stays with the keyboard after the table received another column, which the condition offers too.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OtherStructureKeepsTheCondition() => RunAsync(static async (page, session) =>
    {
        page.Select(1, Name);
        page.Press(PhysicalKey.L, RawInputModifiers.Control);
        page.Type("Ha");
        var input = Interface.Focused(page.View);
        _ = await session.ExecuteAsync(NewColumn, CancellationToken.None);
        page.Press(PhysicalKey.F5);
        await Interface.UntilAsync(() => page.Rows.IndexOf(Note) >= 0);
        await ShownAsync(page, Rows);
        await Assert.That(input).IsTypeOf<TextBox>();
        await Assert.That(Interface.Focused(page.View)).IsSameReferenceAs(input);
        await Assert.That(((List<string>)Interface.Find<AutoCompleteBox>(page.View).ItemsSource!)[^1]).IsEqualTo(Note);
        page.Type("mmer");
        page.Press(PhysicalKey.Enter);
        await Interface.UntilAsync(() => page.Rows.Rows.Count == 1);
        await Assert.That(page.Text(0, Name)).IsEqualTo("Hammer");
    });

    /// <summary>The rows receive the keyboard of the form when the table has no row any more after it received another column.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OtherStructureWithoutRowsKeepsTheKeyboard() => RunAsync(static async (page, session) =>
    {
        await OpenFormAsync(page, Name);
        _ = await session.ExecuteAsync($"{NewColumn}; DELETE FROM items", CancellationToken.None);
        page.Press(PhysicalKey.F5);
        await Interface.UntilAsync(() => page.Rows.IndexOf(Note) >= 0);
        await ShownAsync(page, 0);
        await Assert.That(page.Grid.IsFocused).IsTrue();
    });

    /// <summary>When the field in which the user worked is gone after the structure of the table changed, no other field receives the typed text. The keyboard stays in the form.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OtherStructureWithoutTheFieldChangesNoOther() => RunAsync(static async (page, session) =>
    {
        await OpenFormAsync(page, Name);
        page.Layout.Form.FocusField(page.Rows.IndexOf(Bought));
        await Assert.That(Interface.Focused(page.View)).IsTypeOf<TextBox>();
        _ = await session.ExecuteAsync($"ALTER TABLE items RENAME COLUMN {Bought} TO purchased", CancellationToken.None);
        page.Press(PhysicalKey.F5);
        await Interface.UntilAsync(() => page.Rows.IndexOf(Bought) < 0);
        await ShownAsync(page, Rows);
        await Assert.That(page.Layout.Form.IsKeyboardFocusWithin).IsTrue();
        page.Type("7");
        page.Press(PhysicalKey.S, RawInputModifiers.Control);
        await page.SettleAsync();
        await Assert.That(page.Rows.HasChanges).IsFalse();
        await Assert.That(await page.ReadAsync(Everything)).IsEqualTo(Unchanged);
    });

    /// <summary>The button of a condition that is held down while the table receives another column still removes the condition when it is released.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OtherStructureKeepsThePressedCondition() => RunAsync(static async (page, session) =>
    {
        page.Select(0, Kind);
        page.Section.FilterByValue(FilterOperator.Equal);
        await Interface.UntilAsync(() => page.Section.Arrangement.Filters.Count == 1);
        await page.SettleAsync();
        _ = await session.ExecuteAsync(NewColumn, CancellationToken.None);
        Interface.Draw();
        var remove = Interface.Find<Button>(page.View, static button => Interface.NameOf(button) == RemoveKind);
        var window = TopLevel.GetTopLevel(remove)!;
        var point = remove.TranslatePoint(new Rect(remove.Bounds.Size).Center, window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        await page.Section.RefreshAsync();
        await Interface.UntilAsync(() => page.Rows.IndexOf(Note) >= 0);
        await ShownAsync(page, Rows);
        window.MouseUp(point, MouseButton.Left);
        await Interface.UntilAsync(() => page.Section.Arrangement.Filters.Count == 0);
    });

    /// <summary>A list of values that the user opens while the table is opened with another structure stays open with its row. The table is not replaced until it is read again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OtherStructureLeavesTheOpenList() => RunAsync(static async (page, session) =>
    {
        const string sold = "sold";
        await OpenFormAsync(page, sold);
        var list = (ComboBox)Interface.Focused(page.View)!;
        var reading = await StartRefreshAsync(page, session, NewColumn);
        list.IsDropDownOpen = true;
        reading.Open();
        await Interface.ReportsAsync(page.Shell.Work, "The structure of this table changed.");
        await page.SettleAsync();
        await Assert.That(list is { IsDropDownOpen: true, IsEffectivelyVisible: true }).IsTrue();
        await Assert.That(page.Rows.IndexOf(Note)).IsEqualTo(-1);
        list.IsDropDownOpen = false;
        page.Press(PhysicalKey.F5);
        await Interface.UntilAsync(() => page.Rows.IndexOf(Note) >= 0);
        await ShownAsync(page, Rows);
        await Assert.That(page.Grid.Current).IsEqualTo((0, page.Rows.IndexOf(sold)));
    });

    /// <summary>The button that reads the rows again keeps the keyboard while other rows arrive after a failed refresh.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task NoticeKeepsTheKeyboard() => Interface.RunAsync(static async view =>
    {
        const string again = "Try again";
        var session = new SlowSession(Total);
        var page = await TablePage.OpenAsync(view, session, new(CatalogKind.Table, SlowSession.Table, null));
        await page.CountedAsync(Total);
        session.Wait = Task.FromException(new IOException("The server stopped."));
        page.Press(PhysicalKey.F5);
        await Interface.UntilAsync(() => page.Layout.Notice.IsVisible);
        var button = Interface.Find<Button>(page.Layout.Notice, static button => Interface.NameOf(button) == again);
        await Assert.That(button.Focus(NavigationMethod.Tab)).IsTrue();
        session.Wait = Task.CompletedTask;
        page.Grid.GoTo(Distant);
        await Interface.UntilAsync(() => page.Rows.Rows.Row(Distant) is not null);
        await page.SettleAsync();
        await Assert.That(page.Layout.Notice.IsVisible).IsTrue();
        await Assert.That(Interface.Focused(view) is Button focused && Interface.NameOf(focused) == again).IsTrue();
        page.Press(PhysicalKey.Enter);
        await Interface.UntilAsync(() => !page.Layout.Notice.IsVisible);
        await Assert.That(page.Grid.IsFocused).IsTrue();
    });

    /// <summary>A list of values in the form keeps the keyboard while the page of the next row is read.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ChoiceKeepsTheKeyboardAtTheEndOfAPage() => RunAsync(static async (page, session) =>
    {
        const string sold = "sold";
        const int first = Rows * Rows;
        await RefreshAsync(page, $"INSERT INTO items (id, name, kind_id, sold) SELECT g.value, 'More', 1, TRUE FROM generate_series({first}, {Total}) AS g(value)", Total - first + 1 + Rows);
        await OpenFormAsync(page, sold);
        var list = Interface.Focused(page.View);
        await Assert.That(list).IsTypeOf<ComboBox>();
        var reading = session.Hold(nameof(session.OpenReader));
        page.Grid.Select(Distant, page.Rows.IndexOf(sold));
        await Interface.UntilAsync(() => reading.IsReached);
        await Assert.That(page.Rows.Rows.Row(Distant)).IsNull();
        await Assert.That(Interface.Focused(page.View)).IsSameReferenceAs(list);
        page.Type("f");
        await Assert.That(page.Rows.HasChanges).IsFalse();
        reading.Open();
        await Interface.UntilAsync(() => page.Rows.Rows.Row(Distant) is not null && (list as ComboBox)!.SelectedItem?.ToString() == "true");
        await Assert.That(Interface.Focused(page.View)).IsSameReferenceAs(list);
        await Assert.That(page.Rows.HasChanges).IsFalse();
        page.Type("f");
        await Assert.That(page.Rows.HasChanges).IsTrue();
    });

    /// <summary>A link of the form keeps the keyboard when the rows that refer to this one are found later.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LinkKeepsTheKeyboard() => Interface.RunAsync(static async view =>
    {
        const string link = "Go to customers 2";
        var session = new HeldSession(await TablePage.CreateAsync("""
            CREATE TABLE customers (id INTEGER PRIMARY KEY);
            INSERT INTO customers VALUES (1), (2);
            CREATE TABLE orders (id INTEGER PRIMARY KEY, customer_id INTEGER REFERENCES customers(id));
            INSERT INTO orders VALUES (10, 2);
            CREATE TABLE lines (order_id INTEGER REFERENCES orders(id), line INTEGER, PRIMARY KEY (order_id, line));
            """));
        var reading = session.Hold(nameof(session.DependentsAsync));
        var page = await TablePage.OpenAsync(view, session, new(CatalogKind.Table, "orders", "main"));
        await OpenFormAsync(page, "customer_id");
        var button = Interface.Find<Button>(page.Layout.Form, static button => Interface.NameOf(button) == link);
        await Assert.That(button.Focus(NavigationMethod.Tab)).IsTrue();
        reading.Open();
        await Interface.UntilAsync(() => page.Section.Incoming().Count != 0);
        Interface.Draw();
        _ = Interface.Find<Button>(page.Layout.Form, static button => Interface.NameOf(button) == "Rows of lines with this order_id");
        await Assert.That(Interface.Focused(view) is Button focused && Interface.NameOf(focused) == link).IsTrue();
        page.Press(PhysicalKey.Enter);
        await Interface.UntilAsync(() => page.Shell.Pages.Current?.Item?.Name == "customers");
    });

    /// <summary>A condition above the rows keeps the keyboard when the rows of a search arrive.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ConditionKeepsTheKeyboard() => RunAsync(static async (page, session) =>
    {
        page.Select(0, Kind);
        page.Section.FilterByValue(FilterOperator.Equal);
        await Interface.UntilAsync(() => page.Section.Arrangement.Filters.Count == 1);
        await page.SettleAsync();
        var chip = Interface.Find<Button>(page.View, static button => Interface.NameOf(button) == RemoveKind);
        await Assert.That(page.Layout.Find.Focus()).IsTrue();
        var reading = session.Hold(nameof(session.OpenReader));
        page.Type("ail");
        await Interface.UntilAsync(() => reading.IsReached);
        await Assert.That(chip.Focus(NavigationMethod.Tab)).IsTrue();
        reading.Open();
        await Interface.UntilAsync(() => page.Rows.Rows.Count == 1);
        await page.SettleAsync();
        await Assert.That(Interface.Focused(page.View)).IsSameReferenceAs(chip);
        page.Press(PhysicalKey.Enter);
        await Interface.UntilAsync(() => page.Section.Arrangement.Filters.Count == 0);
        await page.SettleAsync();
        await Assert.That(Interface.Focused(page.View)).IsSameReferenceAs(page.Grid);
    });

    /// <summary>The rows receive the keyboard when the button that stops a slow source goes away.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RowsReceiveTheKeyboardOfCancel() => Interface.RunAsync(static async view =>
    {
        const int total = 1000;
        const string id = "id";
        var reading = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var session = new SlowSession(total);
        var page = await TablePage.OpenAsync(view, session, new(CatalogKind.Table, SlowSession.Table, null));
        await page.CountedAsync(total);
        session.Wait = reading.Task;
        page.Select(0, id);
        page.Section.Sort(0, true, false);
        await Interface.UntilAsync(() => page.Layout.Cancel.IsEffectivelyVisible);
        await Assert.That(page.Layout.Cancel.Focus(NavigationMethod.Tab)).IsTrue();
        reading.SetResult();
        await Interface.UntilAsync(() => !page.Layout.Cancel.IsVisible && page.Text(0, id) == $"{total - 1}");
        await Assert.That(page.Grid.IsFocused).IsTrue();
        page.Press(PhysicalKey.ArrowDown);
        await Assert.That(page.Grid.Current!.Value.Row).IsNotEqualTo(0);
    });

    /// <summary>After a failure, the button that tries again has the keyboard, and the rows have it when they arrive.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FailureKeepsTheKeyboard() => Interface.RunAsync(static async view =>
    {
        const string again = "Try again";
        var opened = new TaskCompletionSource<TableModel>(TaskCreationOptions.RunContinuationsAsynchronously);
        var session = new SlowSession(1) { Describe = () => opened.Task };
        await view.Shell.Sources.AddAsync(session, null);
        var page = new TablePage(view, (UI.Features.Tables.DataSection)view.Shell.OpenTable(session, new(CatalogKind.Table, SlowSession.Table, null), UI.Shell.SectionIds.Data)!.Current!);
        await Interface.UntilAsync(() => page.Grid.Focus());
        opened.SetException(new IOException("The server stopped."));
        await Interface.UntilAsync(() => Interface.Focused(view) is Button focused && Interface.NameOf(focused) == again);
        session.Describe = static () => Task.FromResult(SlowSession.Definition());
        page.Press(PhysicalKey.Enter);
        await Interface.UntilAsync(() => page.Grid.IsEffectivelyVisible && page.Grid.IsFocused);
        await page.SettleAsync();
        await Assert.That(page.Text(0, "id")).IsEqualTo("0");
    });
}
