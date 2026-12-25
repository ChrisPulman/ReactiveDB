// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views.Tables;

namespace ReactiveDB.UI.Tests.Features.Tables;

/// <summary>Checks the form for one row and the ways to related rows.</summary>
public sealed class RowFormTests
{
    /// <summary>Table that others refer to.</summary>
    private const string Customers = "customers";

    /// <summary>Table between the others.</summary>
    private const string Orders = "orders";

    /// <summary>Column of the orders that refers to a customer.</summary>
    private const string Customer = "customer_id";

    /// <summary>Column of the names.</summary>
    private const string Name = "name";

    /// <summary>Name that replaces the first one.</summary>
    private const string Longer = "Adele";

    /// <summary>Button that opens the first customer.</summary>
    private const string FirstLink = "Go to customers 1";

    /// <summary>Fourth row.</summary>
    private const int Fourth = 3;

    /// <summary>Width of the smallest window.</summary>
    private const double SmallWidth = 640;

    /// <summary>Height of the smallest window.</summary>
    private const double SmallHeight = 420;

    /// <summary>Tables that refer to each other, one of them with two columns.</summary>
    private const string Shop = """
        CREATE TABLE customers (id INTEGER PRIMARY KEY, name VARCHAR NOT NULL, note VARCHAR);
        INSERT INTO customers VALUES (1, 'Ada', 'first'), (2, 'Bob', NULL), (3, 'Cleo', NULL);
        CREATE TABLE orders (id INTEGER PRIMARY KEY, customer_id INTEGER REFERENCES customers(id), total INTEGER);
        INSERT INTO orders VALUES (10, 1, 5), (11, 2, 6), (12, 2, 7), (13, NULL, 8);
        CREATE TABLE lines (order_id INTEGER REFERENCES orders(id), line INTEGER, text VARCHAR, PRIMARY KEY (order_id, line));
        INSERT INTO lines VALUES (11, 1, 'a'), (11, 2, 'b'), (12, 1, 'c');
        """;

    /// <summary>Table whose second row refers to no other one.</summary>
    private const string Visits = "visits";

    /// <summary>Customers with their visits.</summary>
    private const string VisitsSql = """
        CREATE TABLE customers (id INTEGER PRIMARY KEY);
        INSERT INTO customers VALUES (1), (2);
        CREATE TABLE visits (id INTEGER PRIMARY KEY, customer_id INTEGER REFERENCES customers(id));
        INSERT INTO visits VALUES (1, 1), (2, NULL), (3, 2);
        """;

    /// <summary>Alt+Enter shows the current row with all its values, which can be changed there, and Ctrl+Down shows the next one.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EditsOneRow() => TablePage.RunAsync(Shop, Customers, static async page =>
    {
        page.Select(0, Name);
        page.Press(PhysicalKey.Enter, RawInputModifiers.Alt);
        await Assert.That(page.Section.ShowsForm).IsTrue();
        await Assert.That(page.Problems()).IsEmpty();
        await Assert.That(Interface.Focused(page.View)).IsSameReferenceAs(Field(page, Name));
        page.Press(PhysicalKey.A, RawInputModifiers.Control);
        page.Type(Longer);
        await Assert.That(page.Section.IsChanged).IsTrue();
        await Assert.That(page.Text(0, Name)).IsEqualTo("Ada");
        page.Press(PhysicalKey.ArrowDown, RawInputModifiers.Control);
        await Assert.That(page.Text(0, Name)).IsEqualTo(Longer);
        await Assert.That(page.Grid.Current!.Value.Row).IsEqualTo(1);
        await Assert.That(Field(page, Name).Text).IsEqualTo("Bob");
        await Assert.That(Interface.Focused(page.View)).IsSameReferenceAs(Field(page, Name));
        page.Press(PhysicalKey.A, RawInputModifiers.Control);
        page.Type("Bert");
        page.Press(PhysicalKey.S, RawInputModifiers.Control);
        await Interface.UntilAsync(() => page.Section.Saver is { IsSaving: false } && !page.Section.IsChanged);
        await page.SettleAsync();
        await Assert.That(page.Texts(Name)).IsEqualTo("Adele Bert Cleo");
        await Assert.That(Field(page, Name).Text).IsEqualTo("Bert");
        page.Press(PhysicalKey.Enter, RawInputModifiers.Alt);
        await Assert.That(page.Section.ShowsForm).IsFalse();
        await Assert.That(Interface.Focused(page.View)).IsSameReferenceAs(page.Grid);
    });

    /// <summary>A field of the form keeps the keyboard after its list of related rows and its larger window, although the rows are beside the form.</summary>
    /// <param name="table">Table.</param>
    /// <param name="column">Column of the field.</param>
    /// <param name="key">Key that opens the window.</param>
    /// <param name="modifiers">Held keys.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Orders, Customer, PhysicalKey.F4, RawInputModifiers.None)]
    [Arguments(Customers, Name, PhysicalKey.F2, RawInputModifiers.Shift)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task WindowsReturnToTheField(string table, string column, PhysicalKey key, RawInputModifiers modifiers) => TablePage.RunAsync(Shop, table, async page =>
    {
        const string other = "3";
        page.Select(0, column);
        page.Press(PhysicalKey.Enter, RawInputModifiers.Alt);
        await Assert.That(page.Layout.ShowsOnlyForm).IsFalse();
        var field = Field(page, column);
        await Assert.That(field.IsFocused).IsTrue();
        page.Press(key, modifiers);
        _ = await page.DialogAsync();
        page.Press(PhysicalKey.Escape);
        await page.ClosedAsync();
        await Assert.That(field.IsFocused).IsTrue();
        page.Press(PhysicalKey.A, RawInputModifiers.Control);
        page.Type(other);
        await Assert.That(field.Text).IsEqualTo(other);
    });

    /// <summary>The form keeps the keyboard when the next row has no link to other rows and the used link goes away.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LostLinkLeavesTheKeyboardInTheForm() => TablePage.RunAsync(VisitsSql, Visits, static async page =>
    {
        page.Select(0, Customer);
        page.Press(PhysicalKey.Enter, RawInputModifiers.Alt);
        var form = page.Layout.Form;
        await Assert.That(form.IsKeyboardFocusWithin).IsTrue();
        await Interface.UntilAsync(() => Shows(page, FirstLink));
        var link = Interface.Find<Button>(form, static button => Interface.NameOf(button) == FirstLink);
        await Assert.That(link.Focus(NavigationMethod.Tab)).IsTrue();
        page.Press(PhysicalKey.ArrowDown, RawInputModifiers.Control);
        await Assert.That(page.Grid.Current!.Value.Row).IsEqualTo(1);
        await Assert.That(form.IsKeyboardFocusWithin).IsTrue();
        page.Press(PhysicalKey.ArrowDown, RawInputModifiers.Control);
        await Assert.That(page.Grid.Current!.Value.Row).IsEqualTo(1 + 1);
        await Assert.That(form.IsKeyboardFocusWithin).IsTrue();
        await Interface.UntilAsync(() => Shows(page, "Go to customers 2"));
    });

    /// <summary>Ctrl+S stores the first text that is typed in the form, while its field still has the keyboard.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SavesTypedText() => TablePage.RunAsync(Shop, Customers, static async page =>
    {
        page.Select(0, Name);
        page.Press(PhysicalKey.Enter, RawInputModifiers.Alt);
        page.Press(PhysicalKey.A, RawInputModifiers.Control);
        page.Type(Longer);
        await page.SaveAsync();
        await Assert.That(page.Message).IsEqualTo("Saved 1 change of customers.");
        await Assert.That(await page.ReadAsync("SELECT name FROM customers ORDER BY id")).IsEqualTo("Adele Bob Cleo");
    });

    /// <summary>Alt Gr and 0 type } on a German keyboard of Windows, which must not remove the value of the field.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task AltGrTypesInField() => TablePage.RunAsync(Shop, Customers, static async page =>
    {
        page.Select(0, Name);
        page.Press(PhysicalKey.Enter, RawInputModifiers.Alt);
        page.Press(PhysicalKey.End);
        page.Press(PhysicalKey.Digit0, RawInputModifiers.Control | RawInputModifiers.Alt);
        page.Type("}");
        await Assert.That(Field(page, Name).Text).IsEqualTo("Ada}");
        page.Press(PhysicalKey.Digit0, RawInputModifiers.Control);
        await Assert.That(string.IsNullOrEmpty(Field(page, Name).Text)).IsTrue();
    });

    /// <summary>A narrow window shows the form in place of the rows, and a new row can be filled in there.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task AddsRowInNarrowWindow() => TablePage.RunAsync(Shop, Customers, static async page =>
    {
        Interface.Resize(page.View, SmallWidth, SmallHeight);
        page.Select(1, Name);
        page.Press(PhysicalKey.Enter, RawInputModifiers.Alt);
        await Assert.That(page.Layout.ShowsOnlyForm).IsTrue();
        await Assert.That(page.Problems()).IsEmpty();
        page.Press(PhysicalKey.N, RawInputModifiers.Control | RawInputModifiers.Shift);
        await Assert.That(page.Grid.Current!.Value.Row).IsEqualTo(Fourth);
        await Assert.That(Interface.Focused(page.View)).IsSameReferenceAs(Field(page, "id"));
        page.Type("4");
        page.Press(PhysicalKey.Tab);
        await Assert.That(Interface.Focused(page.View)).IsSameReferenceAs(Field(page, Name));
        page.Type("Dora");
        page.Press(PhysicalKey.S, RawInputModifiers.Control);
        await Interface.UntilAsync(() => page.Section.Saver is { IsSaving: false } && !page.Section.IsChanged);
        await page.SettleAsync();
        await Assert.That(page.Texts(Name)).IsEqualTo("Ada Bob Cleo Dora");
        page.Press(PhysicalKey.L, RawInputModifiers.Control);
        await Assert.That(page.Section.ShowsForm).IsFalse();
        await Assert.That(page.Problems()).IsEmpty();
        page.Press(PhysicalKey.Escape);
        page.Select(1, Name);
        await Interface.UntilAsync(() => page.Section.Incoming().Count != 0);
        page.Press(PhysicalKey.Enter, RawInputModifiers.Alt);
        await Assert.That(Interface.Find<Button>(page.View, static button => Equals(button.Content, "Related rows")).IsEffectivelyVisible).IsTrue();
    });

    /// <summary>The form and the menu lead to the row of another table and to the rows that refer to this one, for the row that is shown now.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FollowsRelatedRows() => TablePage.RunAsync(Shop, Orders, static async page =>
    {
        page.Select(0, Customer);
        page.Press(PhysicalKey.Enter, RawInputModifiers.Alt);
        page.Press(PhysicalKey.ArrowDown, RawInputModifiers.Control);
        await Assert.That(page.Grid.Current!.Value.Row).IsEqualTo(1);
        await Assert.That(page.Problems()).IsEmpty();
        await Interface.UntilAsync(() => page.Section.Incoming().Count != 0);
        page.Click("Rows of lines with this order_id");
        var lines = await CurrentAsync(page, "lines");
        await Assert.That(lines.Chips()).IsEqualTo("order_id is 11");
        await Assert.That(lines.Texts("text")).IsEqualTo("a b");
        lines.Select(1, "text");
        await lines.Shell.Commands.RunAsync("rows-referenced");
        var order = await CurrentAsync(page, Orders);
        await Assert.That(order.Texts("id")).IsEqualTo("11");
        const string link = "Go to customers 2";
        await Interface.UntilAsync(() => Shows(order, link));
        order.Click(link);
        var customer = await CurrentAsync(page, Customers);
        await Assert.That(customer.Texts(Name)).IsEqualTo("Bob");
        customer.Select(0, Name);
        await Interface.UntilAsync(() => customer.Section.Incoming().Count != 0);
        await customer.Shell.Commands.RunAsync("rows-referring");
        await Assert.That((await CurrentAsync(page, Orders)).Texts("id")).IsEqualTo("11 12");
    });

    /// <summary>A column without a value leads nowhere, and the command explains it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ExplainsMissingReference() => TablePage.RunAsync(Shop, Orders, static async page =>
    {
        page.Select(Fourth, Customer);
        await Assert.That(page.Section.Outgoing()).IsEmpty();
        page.Select(0, Customer);
        await Assert.That(page.Section.Outgoing()[0].Title).IsEqualTo(FirstLink);
        await Interface.UntilAsync(() => page.Section.Incoming().Count != 0);
        await Assert.That(page.Section.Incoming()[0].Title).IsEqualTo("Rows of lines with this order_id");
    });

    /// <summary>Finds the input of a column in the form.</summary>
    /// <param name="page">Page.</param>
    /// <param name="column">Column name.</param>
    /// <returns>The input.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static TextBox Field(TablePage page, string column) =>
        Interface.Find<TextBox>(Interface.Find<RowForm>(page.Section.View), box => Avalonia.Automation.AutomationProperties.GetName(box) == column);

    /// <summary>Returns whether a page shows a link to a related row.</summary>
    /// <param name="page">Table page.</param>
    /// <param name="link">Text of the link.</param>
    /// <returns><see langword="true"/> after the link was read.</returns>
    private static bool Shows(TablePage page, string link)
    {
        foreach (var visual in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(page.View))
        {
            if (visual is Button { IsEffectivelyVisible: true } button && Interface.NameOf(button) == link)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Waits until a table is visible.</summary>
    /// <param name="page">Any page.</param>
    /// <param name="table">Table name.</param>
    /// <returns>Its page.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task<TablePage> CurrentAsync(TablePage page, string table) => TablePage.OpenAsync(page.View, page.Section.Session, new(CatalogKind.Table, table, "main"));
}
