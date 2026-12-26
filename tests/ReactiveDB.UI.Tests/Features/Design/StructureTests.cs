// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Features.Design;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Design;
using ReactiveDB.UI.Tests.Features.Tables;
using ReactiveDB.UI.Tests.Features.Transfer;
using ReactiveDB.UI.Tests.State.Design;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Design;

namespace ReactiveDB.UI.Tests.Features.Design;

/// <summary>Tests the structure section with real key presses.</summary>
public sealed class StructureTests
{
    /// <summary>Text of the button that runs reviewed changes.</summary>
    private const string Run = "Run these changes";

    /// <summary>Table that another one refers to.</summary>
    private const string Customers = "customers";

    /// <summary>Table that refers to the customers.</summary>
    private const string Orders = "orders";

    /// <summary>New name of the city column.</summary>
    private const string Town = "town";

    /// <summary>Second new name of the city column.</summary>
    private const string Towns = "towns";

    /// <summary>Columns of the customers after the second change.</summary>
    private const string RenamedColumns = "id, name, towns";

    /// <summary>Report after a change.</summary>
    private const string Changed = "Changed customers.";

    /// <summary>Position of the city column.</summary>
    private const int City = 2;

    /// <summary>Tables of the tests.</summary>
    private const string Script = """
        CREATE TABLE customers(id INTEGER PRIMARY KEY, name VARCHAR NOT NULL, city VARCHAR);
        CREATE TABLE orders(id INTEGER PRIMARY KEY, customer INTEGER REFERENCES customers(id), total DECIMAL(10,2) CHECK (total >= 0));
        CREATE INDEX customers_city_idx ON customers(city);
        INSERT INTO customers VALUES (1, 'Ann', 'Oslo'), (2, 'Bo', 'Rome');
        """;

    /// <summary>Verifies that columns can be added, renamed and stored with the keyboard only.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ColumnsAreChangedWithTheKeyboard() => Interface.RunAsync(static async view =>
    {
        var session = await DesignWindow.OpenAsync(view, Script);
        var designer = await DesignWindow.OpenStructureAsync(view, session, Customers);
        await Assert.That(NameOfFocus(view)).IsEqualTo("Name of column 1");

        // Without a change, the key does nothing instead of asking for an editor.
        Interface.Press(view, PhysicalKey.S, RawInputModifiers.Control);
        await Assert.That(view.Shell.Work.Latest.Value.Text ?? string.Empty).DoesNotContain("editor");
        Interface.Press(view, PhysicalKey.ArrowDown);
        Interface.Press(view, PhysicalKey.ArrowDown);
        Interface.Type(view, Town);
        await Assert.That(designer.Design.Current.Indexes[0].Parts[0]).IsEqualTo(Town);
        Interface.Press(view, PhysicalKey.Enter);
        await Assert.That(NameOfFocus(view)).IsEqualTo("Name of column 4");
        Interface.Type(view, "created_at");
        await Assert.That(designer.Design.Current.Columns[3].Type).IsEqualTo("TIMESTAMP");
        Interface.Press(view, PhysicalKey.ArrowUp, RawInputModifiers.Alt);
        await Assert.That(NameOfFocus(view)).IsEqualTo("Name of column 3");
        await Assert.That(view.Shell.Pages.Current!.Title.Value.IsChanged).IsTrue();

        // The shortcuts of the page also work while the keyboard is elsewhere in the window.
        Interface.Press(view, PhysicalKey.F6, RawInputModifiers.Shift);
        await Assert.That(designer.IsKeyboardFocusWithin).IsFalse();
        Interface.Press(view, PhysicalKey.Z, RawInputModifiers.Control);
        await Assert.That(designer.Design.CanRedo).IsTrue();
        Interface.Press(view, PhysicalKey.Y, RawInputModifiers.Control);
        await Assert.That(designer.Design.CanRedo).IsFalse();
        Interface.Press(view, PhysicalKey.S, RawInputModifiers.Control);
        var dialog = await DesignWindow.DialogAsync(view);
        await Assert.That(DesignWindow.Texts(dialog)).Contains("1. ");
        await DesignWindow.AcceptAsync(view, Run);
        await Interface.UntilAsync(() => !designer.Design.IsChanged);
        var table = await DesignWindow.DescribeAsync(session, Customers);
        await Assert.That(DesignWindow.Columns(table)).IsEqualTo("id, name, created_at, town");
        await Assert.That(table.ReferencedBy.Count).IsEqualTo(1);
        await Interface.UntilAsync(() => view.Shell.Work.Latest.Value.Text == Changed);
    });

    /// <summary>Verifies that data is deleted only after typing the name, and that undo works across fields.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DeletingDataNeedsConfirmation() => Interface.RunAsync(static async view =>
    {
        var session = await DesignWindow.OpenAsync(view, Script);
        var designer = await DesignWindow.OpenStructureAsync(view, session, Customers);
        Interface.Press(view, PhysicalKey.ArrowDown);
        Interface.Press(view, PhysicalKey.ArrowDown);
        Interface.Press(view, PhysicalKey.Delete, RawInputModifiers.Control | RawInputModifiers.Shift);
        await Assert.That(DesignWindow.Columns(designer.Design.Current)).IsEqualTo("id, name");
        await Assert.That(designer.Design.Current.Indexes).IsEmpty();
        Interface.Press(view, PhysicalKey.Z, RawInputModifiers.Control);
        await Assert.That(designer.Design.IsChanged).IsFalse();
        Interface.Press(view, PhysicalKey.Y, RawInputModifiers.Control);
        Interface.Press(view, PhysicalKey.S, RawInputModifiers.Control);
        var dialog = await DesignWindow.DialogAsync(view);
        var texts = DesignWindow.Texts(dialog);
        await Assert.That(texts).Contains("Deletes data");
        await Assert.That(texts).Contains("customers has 2 rows. Some steps delete data for good.");
        var run = Interface.Find<Button>(dialog, static button => Interface.NameOf(button) == Run);
        await Assert.That(run.IsEffectivelyEnabled).IsFalse();
        Interface.Type(view, Customers);
        await Assert.That(run.IsEffectivelyEnabled).IsTrue();
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => !view.Shell.Dialogs.IsOpen && !designer.Design.IsChanged);
        await Assert.That(DesignWindow.Columns(await DesignWindow.DescribeAsync(session, Customers))).IsEqualTo("id, name");
    });

    /// <summary>Verifies that mistakes are explained and that nothing runs.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MistakesAreExplained() => Interface.RunAsync(static async view =>
    {
        var session = await DesignWindow.OpenAsync(view, Script);
        var designer = await DesignWindow.OpenStructureAsync(view, session, Customers);
        Interface.Press(view, PhysicalKey.ArrowDown);
        Interface.Type(view, "id");
        await Assert.That(DesignWindow.Texts(designer)).Contains("Two columns are named id.");
        Interface.Press(view, PhysicalKey.S, RawInputModifiers.Control);
        await Interface.UntilAsync(() => view.Shell.Work.Items.Value.Count == 0);
        await Assert.That(view.Shell.Dialogs.IsOpen).IsFalse();
        Interface.Press(view, PhysicalKey.Z, RawInputModifiers.Control);
        designer.Design.Edit(null, static table => DesignEdits.Set(table, 1, table.Columns[1] with { Type = "NOTYPE" }));
        Interface.Press(view, PhysicalKey.S, RawInputModifiers.Control);
        await Interface.UntilAsync(() => DesignWindow.Texts(designer).Contains("NOTYPE is not a type.", StringComparison.Ordinal));
        Interface.Press(view, PhysicalKey.Z, RawInputModifiers.Control);
        designer.Design.Edit(null, static table => table with { Checks = [new(null, "id > 1")] });
        Interface.Press(view, PhysicalKey.S, RawInputModifiers.Control);
        var dialog = await DesignWindow.DialogAsync(view);
        Interface.Click(dialog, Run);
        await Interface.UntilAsync(() => DesignWindow.Texts(dialog).Contains("Nothing was changed.", StringComparison.Ordinal));
        Interface.Press(view, PhysicalKey.Escape);
        await Interface.UntilAsync(() => !view.Shell.Dialogs.IsOpen);
        await Assert.That(designer.Design.IsChanged).IsTrue();
        await Assert.That((await DesignWindow.DescribeAsync(session, Customers)).Checks).IsEmpty();
    });

    /// <summary>Verifies that the columns of a view are shown again after the view changed somewhere else.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ViewsAreReadAgain() => Interface.RunAsync(static async view =>
    {
        var session = await DesignWindow.OpenAsync(view, $"{Script} CREATE VIEW towns AS SELECT id, city FROM customers;");
        _ = view.Shell.OpenTable(session, new(CatalogKind.View, "towns", DesignWindow.Schema), SectionIds.Structure);
        var designer = await DesignWindow.DesignerAsync(view);
        await Assert.That(DesignWindow.Texts(designer)).Contains("city");
        _ = await session.ExecuteAsync("CREATE OR REPLACE VIEW towns AS SELECT id, name FROM customers", CancellationToken.None);
        Interface.Press(view, PhysicalKey.F5);
        await Interface.UntilAsync(() => DesignWindow.Texts(designer).Contains("name", StringComparison.Ordinal));
        await Assert.That(DesignWindow.Texts(designer)).DoesNotContain("city");
    });

    /// <summary>Verifies that rows which were shown before a column moved follow the new order, because nobody chose another one.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RowsFollowMovedColumns() => Interface.RunAsync(static async view =>
    {
        var session = await DesignWindow.OpenAsync(view, Script);
        var item = new CatalogItem(CatalogKind.Table, Customers, DesignWindow.Schema);
        var page = await TablePage.OpenAsync(view, session, item);
        await Assert.That(page.Rows.Table.Columns[1].Name).IsEqualTo("name");
        var designer = await DesignWindow.OpenStructureAsync(view, session, Customers);
        designer.Design.Edit(null, static table => DesignEdits.Move(table, City, -1));
        Interface.Press(view, PhysicalKey.S, RawInputModifiers.Control);
        _ = await DesignWindow.DialogAsync(view);
        await DesignWindow.AcceptAsync(view, Run);
        await Interface.UntilAsync(() => !designer.Design.IsChanged);
        page = await TablePage.OpenAsync(view, session, item);
        await Interface.UntilAsync(() => page.Section.Rows is { } rows && rows.Table.Columns[1].Name == "city");
        await Assert.That(string.Join(' ', page.Grid.Columns.Order)).IsEqualTo("0 1 2");
    });

    /// <summary>Verifies that the keyboard returns to the column whose settings were open.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SettingsReturnToTheirColumn() => Interface.RunAsync(static async view =>
    {
        var session = await DesignWindow.OpenAsync(view, Script);
        var designer = await DesignWindow.OpenStructureAsync(view, session, Customers);
        await Assert.That(NameOfFocus(view)).IsEqualTo("Name of column 1");
        designer.Open(new(DesignPart.Columns, City));
        _ = await DesignWindow.DialogAsync(view);
        Interface.Press(view, PhysicalKey.Escape);
        await Interface.UntilAsync(() => !view.Shell.Dialogs.IsOpen);
        await Assert.That(NameOfFocus(view)).IsEqualTo("Name of column 3");
    });

    /// <summary>Verifies that the settings of a column say why the default value is not offered.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MissingDefaultValueIsExplained() => Interface.RunAsync(static async view =>
    {
        const string numbered = "The next number takes the place of a default value.";
        var session = await DesignWindow.OpenAsync(view, Script);
        var designer = await DesignWindow.OpenStructureAsync(view, session, Customers);
        designer.Open(new(DesignPart.Columns, City));
        var dialog = await DesignWindow.DialogAsync(view);
        await Assert.That(DesignWindow.Texts(dialog)).DoesNotContain(numbered);
        Interface.Click(Interface.Find<CheckBox>(dialog, static box => AutomationProperties.GetName(box) == "New rows get the next number"));
        await Interface.UntilAsync(() => DesignWindow.Texts(dialog).Contains(numbered, StringComparison.Ordinal));
        await Assert.That(string.Join('\n', LayoutCheck.Problems(dialog))).IsEmpty();
        Interface.Click(Interface.Find<CheckBox>(dialog, static box => AutomationProperties.GetName(box) == "New rows get the next number"));
        await Interface.UntilAsync(() => !DesignWindow.Texts(dialog).Contains(numbered, StringComparison.Ordinal));
        Interface.Press(view, PhysicalKey.Escape);
    });

    /// <summary>Verifies that a formula says why the default value is not offered. ReactiveDB has no formulas, so the table is in SQLite.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task FormulaExplainsMissingDefaultValue()
    {
        using var directory = new TemporaryDirectory();
        await Interface.RunAsync(async view =>
        {
            const string written = "The formula writes every value, so there is no default value.";
            var session = await SourceFactory.OpenSqliteAsync(directory.File("shop.sqlite"), true, CancellationToken.None);
            _ = await session.ExecuteAsync(Script, CancellationToken.None);
            await DesignWindow.AddAsync(view, session);
            var designer = await DesignWindow.OpenStructureAsync(view, session, Customers, null);
            designer.Open(new(DesignPart.Columns, City));
            var dialog = await DesignWindow.DialogAsync(view);
            await Assert.That(DesignWindow.Texts(dialog)).Contains("Default value");
            await Assert.That(DesignWindow.Texts(dialog)).DoesNotContain(written);
            FormKeys.Enter(view, "Formula", "id * 2");
            await Interface.UntilAsync(() => DesignWindow.Texts(dialog).Contains(written, StringComparison.Ordinal));
            await Assert.That(DesignWindow.Texts(dialog)).DoesNotContain("Default value");
            await Assert.That(string.Join('\n', LayoutCheck.Problems(dialog))).IsEmpty();
            Interface.Press(view, PhysicalKey.Escape);
        });
    }

    /// <summary>Verifies that a statement that creates no trigger stays in its form with the reason.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task UnusableTriggersAreExplained() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        const string statement = "SELECT 1";
        const string script = "CREATE TABLE shops(id INTEGER PRIMARY KEY, name TEXT); CREATE TRIGGER noted AFTER DELETE ON shops BEGIN DELETE FROM shops WHERE id = old.id + 1; END;";
        var session = await SourceFactory.OpenSqliteAsync(directory.File("shop.sqlite"), true, CancellationToken.None);
        _ = await session.ExecuteAsync(script, CancellationToken.None);
        await DesignWindow.AddAsync(view, session);
        var designer = await DesignWindow.OpenStructureAsync(view, session, "shops", null);
        designer.Open(new(DesignPart.Triggers, 0));
        var dialog = await DesignWindow.DialogAsync(view);
        FormKeys.Enter(view, "Statement", statement);
        Interface.Click(dialog, "Apply");
        await Interface.UntilAsync(() => DesignWindow.Texts(dialog).Contains("The statement has to start with CREATE TRIGGER.", StringComparison.Ordinal));
        await Assert.That(Interface.Find<TextBox>(dialog, static box => AutomationProperties.GetName(box) == "Statement").Text).IsEqualTo(statement);
        await Assert.That(designer.Design.IsChanged).IsFalse();
    });

    /// <summary>Verifies that the Enter key runs reviewed changes that keep all data, and that nothing else is needed.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task HarmlessChangesRunWithEnter() => Interface.RunAsync(static async view =>
    {
        var session = await DesignWindow.OpenAsync(view, Script);
        var designer = await DesignWindow.OpenStructureAsync(view, session, Customers);
        Interface.Type(view, "number");
        Interface.Press(view, PhysicalKey.S, RawInputModifiers.Control);
        _ = await DesignWindow.DialogAsync(view);
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => !view.Shell.Dialogs.IsOpen);
        await Interface.UntilAsync(() => !designer.Design.IsChanged);
        await Assert.That(DesignWindow.Columns(await DesignWindow.DescribeAsync(session, Customers))).IsEqualTo("number, name, city");
    });

    /// <summary>Verifies that the page stops asking for a change that somebody else made in the meantime.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FinishedChangesAreTakenOver() => Interface.RunAsync(static async view =>
    {
        var session = await DesignWindow.OpenAsync(view, Script);
        var designer = await DesignWindow.OpenStructureAsync(view, session, Customers);
        Interface.Press(view, PhysicalKey.ArrowDown);
        Interface.Type(view, Town);
        _ = await session.ExecuteAsync("ALTER TABLE customers RENAME COLUMN name TO town", CancellationToken.None);
        Interface.Press(view, PhysicalKey.S, RawInputModifiers.Control);
        await Interface.UntilAsync(() => !designer.Design.IsChanged);
        await Interface.ReportsAsync(view.Shell.Work, "customers already has this structure.");
        await Assert.That(designer.Design.Current.Columns[1].Name).IsEqualTo(Town);
    });

    /// <summary>Verifies that a change made while the source is still asked about the first one is part of the same review.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ChangesDuringTheCheckAreReviewed() => Interface.RunAsync(static async view =>
    {
        var session = await DesignWindow.OpenHeldAsync(view, Script);
        var designer = await DesignWindow.OpenStructureAsync(view, session, Customers);
        Interface.Press(view, PhysicalKey.ArrowDown);
        Interface.Type(view, "title");
        var checking = session.Hold(nameof(ISchemaCatalog.DependentsAsync));
        Interface.Press(view, PhysicalKey.S, RawInputModifiers.Control);
        await Interface.UntilAsync(() => checking.IsReached);
        Interface.Press(view, PhysicalKey.ArrowDown);
        Interface.Type(view, Town);
        checking.Open();
        var dialog = await DesignWindow.DialogAsync(view);
        await Assert.That(DesignWindow.Texts(dialog)).Contains(" title").And.Contains($" {Town}");
        await DesignWindow.AcceptAsync(view, Run);
        await Interface.UntilAsync(() => !designer.Design.IsChanged);
        await Assert.That(DesignWindow.Columns(await DesignWindow.DescribeAsync(session, Customers))).IsEqualTo("id, title, town");
    });

    /// <summary>Verifies that text typed directly after a review stays when the structure has been read again.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ChangesAfterTheReviewStay() => Interface.RunAsync(static async view =>
    {
        var session = await DesignWindow.OpenHeldAsync(view, Script);
        var designer = await RenameCityAsync(view, session);
        var reading = session.Hold(nameof(ISchemaCatalog.DescribeAsync));
        await RunAsync(view);
        await Interface.UntilAsync(() => reading.IsReached);
        Interface.Type(view, "s");
        reading.Open();
        await Interface.ReportsAsync(view.Shell.Work, Changed);
        var column = designer.Design.Current.Columns[City];
        await Assert.That((column.Name, column.Original, designer.Design.IsChanged)).IsEqualTo((Towns, Town, true));
        Interface.Press(view, PhysicalKey.S, RawInputModifiers.Control);
        _ = await DesignWindow.DialogAsync(view);
        await DesignWindow.AcceptAsync(view, Run);
        await Interface.UntilAsync(() => !designer.Design.IsChanged);
        var table = await DesignWindow.DescribeAsync(session, Customers);
        await Assert.That((DesignWindow.Columns(table), table.Indexes.Count)).IsEqualTo((RenamedColumns, 1));
        await Assert.That(await DesignSource.ValueAsync(session, "SELECT MAX(towns) FROM customers")).IsEqualTo("Rome");
    });

    /// <summary>Verifies that a review requested while the explorer is still read after the previous one opens when that is done.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EarlyRequestsForAReviewCount() => Interface.RunAsync(static async view =>
    {
        var session = await DesignWindow.OpenHeldAsync(view, Script);
        var designer = await RenameCityAsync(view, session);
        var listing = session.Hold(nameof(ISchemaCatalog.BrowseAsync));
        await RunAsync(view);
        await Interface.UntilAsync(() => listing.IsReached && !designer.Design.IsChanged);
        Interface.Type(view, "s");
        Interface.Press(view, PhysicalKey.S, RawInputModifiers.Control);
        listing.Open();
        var dialog = await DesignWindow.DialogAsync(view);
        await Assert.That(DesignWindow.Texts(dialog)).Contains(Towns);
        await DesignWindow.AcceptAsync(view, Run);
        await Interface.UntilAsync(() => !designer.Design.IsChanged);
        await Assert.That(DesignWindow.Columns(await DesignWindow.DescribeAsync(session, Customers))).IsEqualTo(RenamedColumns);
    });

    /// <summary>Verifies that a review requested while the table is still read after a canceled one opens when that is done.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RequestsAfterACanceledReviewCount() => Interface.RunAsync(static async view =>
    {
        var session = await DesignWindow.OpenHeldAsync(view, Script);
        var designer = await RenameCityAsync(view, session);
        var reading = session.Hold(nameof(ISchemaCatalog.DescribeAsync));
        Interface.Press(view, PhysicalKey.Escape);
        await Interface.UntilAsync(() => reading.IsReached && !view.Shell.Dialogs.IsOpen);
        designer.Design.Edit(null, static table => DesignEdits.Rename(table, City, Towns, SqlDialects.Native));
        Interface.Press(view, PhysicalKey.S, RawInputModifiers.Control);
        reading.Open();
        var dialog = await DesignWindow.DialogAsync(view);
        await Assert.That(DesignWindow.Texts(dialog)).Contains(Towns);
        await DesignWindow.AcceptAsync(view, Run);
        await Interface.UntilAsync(() => !designer.Design.IsChanged);
        await Assert.That(DesignWindow.Columns(await DesignWindow.DescribeAsync(session, Customers))).IsEqualTo(RenamedColumns);
    });

    /// <summary>Verifies that a value entered in the rows while the explorer is still read after a change of the structure is not lost.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RowsEnteredAfterTheReviewStay() => Interface.RunAsync(static async view =>
    {
        var session = await DesignWindow.OpenHeldAsync(view, Script);
        var item = new CatalogItem(CatalogKind.Table, Customers, DesignWindow.Schema);
        _ = await TablePage.OpenAsync(view, session, item);
        var designer = await RenameCityAsync(view, session);
        var listing = session.Hold(nameof(ISchemaCatalog.BrowseAsync));
        await RunAsync(view);
        await Interface.UntilAsync(() => listing.IsReached && !designer.Design.IsChanged);
        var page = await TablePage.OpenAsync(view, session, item);
        page.Select(0, "name");
        page.Type("Eve");
        page.Press(PhysicalKey.Enter);
        await Assert.That(page.Section.IsChanged).IsTrue();
        listing.Open();
        await Interface.ReportsAsync(view.Shell.Work, Changed);
        page = await TablePage.OpenAsync(view, session, item);
        await Assert.That((page.Section.IsChanged, page.Text(0, "name"))).IsEqualTo((true, "Eve"));
        await Assert.That(page.Rows.IndexOf(Town)).IsEqualTo(City);
    });

    /// <summary>Verifies that rows that the user gave up are not asked about again when their table was renamed or deleted, and that all pages follow.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DiscardedRowsAreAskedAboutOnce() => Interface.RunAsync(static async view =>
    {
        var session = await DesignWindow.OpenAsync(view, Script);
        var item = new CatalogItem(CatalogKind.Table, Orders, DesignWindow.Schema);
        await EnterRowAsync(view, session, item);
        await DesignWindow.RunAsync(view, CommandIds.Rename, session, item);
        await DiscardAsync(view, "New name");
        Interface.Type(view, Town);
        await DesignWindow.AcceptAsync(view, "Rename");
        await Interface.ReportsAsync(view.Shell.Work, "Renamed orders to town.");
        await Assert.That((view.Shell.Dialogs.IsOpen, view.Shell.Pages.Items.Count, view.Shell.Pages.Current?.Item?.Name)).IsEqualTo((false, 1, Town));

        item = item with { Name = Town };
        await EnterRowAsync(view, session, item);
        await DesignWindow.RunAsync(view, CommandIds.Drop, session, item);
        await DiscardAsync(view, "Delete table town?");
        await DesignWindow.AcceptAsync(view, "Delete table");
        await Interface.ReportsAsync(view.Shell.Work, "Deleted town.");
        await Assert.That((view.Shell.Dialogs.IsOpen, view.Shell.Pages.Items.Count)).IsEqualTo((false, 0));
    });

    /// <summary>Verifies that a column that becomes required names its missing values, and that the dialog then starts on the way out.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MissingValuesAreCounted() => Interface.RunAsync(static async view =>
    {
        var session = await DesignWindow.OpenAsync(view, $"{Script} INSERT INTO customers VALUES (3, 'Cy', NULL);");
        var designer = await DesignWindow.OpenStructureAsync(view, session, Customers);
        designer.Design.Edit(null, static table => DesignEdits.Set(table, City, table.Columns[City] with { Required = true }));
        Interface.Press(view, PhysicalKey.S, RawInputModifiers.Control);
        var dialog = await DesignWindow.DialogAsync(view);
        await Assert.That(DesignWindow.Texts(dialog)).Contains("some rows have no value in them: city (1 row).");
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => !view.Shell.Dialogs.IsOpen);
        await Assert.That(designer.Design.IsChanged).IsTrue();
    });

    /// <summary>Verifies that a canceled change says what it leaves behind.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CanceledChangesAreExplained() => Interface.RunAsync(static async view =>
    {
        var session = await DesignWindow.OpenAsync(view, Script);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var review = DesignReview.ShowAsync(view.Shell, new(session, "Change customers?", Run, [new("SELECT 1", "Wait")])
        {
            Run = async (_, _, token) =>
            {
                started.SetResult();
                await Task.Delay(Timeout.Infinite, token).ConfigureAwait(false);
            },
        });
        var dialog = await DesignWindow.DialogAsync(view);
        Interface.Click(dialog, Run);
        await started.Task;
        Interface.Press(view, PhysicalKey.Escape);
        await Interface.UntilAsync(() => DesignWindow.Texts(dialog).Contains("Canceled. Nothing was changed.", StringComparison.Ordinal));
        Interface.Press(view, PhysicalKey.Escape);
        await Assert.That(await review).IsFalse();
    });

    /// <summary>Verifies that a failed script says which steps stay, and that the source is read again only when some of them do.</summary>
    /// <param name="engine">Engine.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(typeof(DesignSource), nameof(DesignSource.All))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task KeptStepsAreShown(string engine) => Interface.RunAsync(view => DesignSource.OpenAsync(engine, async (session, schema) =>
    {
        var item = new CatalogItem(CatalogKind.Table, "notes", schema);
        var table = session.Dialect.Relation(item);
        _ = await session.ExecuteAsync($"CREATE TABLE {table} (id INTEGER PRIMARY KEY)", CancellationToken.None);
        var reads = 0;
        var add = new DesignStep($"ALTER TABLE {table} ADD COLUMN title INTEGER", "Add title");
        var review = DesignReview.ShowAsync(view.Shell, new(session, "Change notes?", Run, [add, add with { Summary = "Add title again" }]) { Reload = ReloadAsync });
        var dialog = await DesignWindow.DialogAsync(view);
        Interface.Click(dialog, Run);
        var isKept = (session.Dialect.Features & DialectFeatures.TransactionalDesign) == 0;
        var rest = isKept ? "Steps that already ran stay in place" : "Nothing was changed.";
        await Interface.UntilAsync(() => DesignWindow.Texts(dialog).Contains(rest, StringComparison.Ordinal));
        Interface.Press(view, PhysicalKey.Escape);
        await Assert.That(await review).IsFalse();
        await Assert.That(reads).IsEqualTo(isKept ? 1 : 0);
        await Assert.That((await session.DescribeAsync(item, CancellationToken.None)).Column("title") is not null).IsEqualTo(isKept);

        Task ReloadAsync()
        {
            reads++;
            return Task.CompletedTask;
        }
    }));

    /// <summary>Verifies that a wide page shows the buttons for its parts from the start, and that a narrow one hides them.</summary>
    /// <param name="width">Width of the window.</param>
    /// <param name="isShown">Whether the buttons fit.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments(1600, true)]
    [Arguments(700, false)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PartsAreCounted(int width, bool isShown) => Interface.RunAsync(async view =>
    {
        const double height = 800;
        Interface.Resize(view, width, height);
        var session = await DesignWindow.OpenAsync(view, Script);
        var designer = await DesignWindow.OpenStructureAsync(view, session, Customers);
        designer.UpdateLayout();
        await Assert.That(DesignWindow.Texts(designer).Contains("Columns 3", StringComparison.Ordinal)).IsEqualTo(isShown);
    });

    /// <summary>Verifies the forms for keys, references, checks and indexes.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PartsAreAdded() => Interface.RunAsync(static async view =>
    {
        var session = await DesignWindow.OpenAsync(view, Script);
        var designer = await DesignWindow.OpenStructureAsync(view, session, Orders);
        await Assert.That(designer.Design.Current.ForeignKeys.Count).IsEqualTo(1);
        designer.Add(DesignPart.Indexes);
        var dialog = await DesignWindow.DialogAsync(view);
        var list = Interface.Find<ListBox>(dialog);
        _ = list.ContainerFromIndex(1)!.Focus();
        Interface.Press(view, PhysicalKey.ArrowDown);
        Interface.Press(view, PhysicalKey.Space);
        await Assert.That(Interface.Find<TextBox>(dialog, static box => AutomationProperties.GetName(box) == "Name").Text).IsEqualTo("orders_total_idx");
        await DesignWindow.AcceptAsync(view, "Add index");
        await Assert.That(designer.Design.Current.Indexes[0].Parts).IsEquivalentTo(["total"]);
        designer.Add(DesignPart.Checks);
        dialog = await DesignWindow.DialogAsync(view);
        Interface.Type(view, "total < 1000");
        await DesignWindow.AcceptAsync(view, "Add check");
        await Assert.That(designer.Design.Current.Checks[^1].Expression).IsEqualTo("total < 1000");
        designer.Remove(new(DesignPart.References, 0));
        designer.Add(DesignPart.References);
        dialog = await DesignWindow.DialogAsync(view);
        await Interface.UntilAsync(() => DesignWindow.Texts(dialog).Contains(Customers, StringComparison.Ordinal));
        list = Interface.Find<ListBox>(dialog);
        _ = list.ContainerFromIndex(0)!.Focus();
        Interface.Press(view, PhysicalKey.ArrowDown);
        Interface.Press(view, PhysicalKey.Space);

        // The columns of the other table are read after the table is known.
        await Interface.UntilAsync(() => Interface.Find<ListBox>(dialog, other => !ReferenceEquals(other, list)).ItemCount != 0);
        await DesignWindow.AcceptAsync(view, "Add reference");
        await Assert.That(designer.Design.Current.ForeignKeys[0].TargetColumns).IsEquivalentTo(["id"]);
        Interface.Press(view, PhysicalKey.S, RawInputModifiers.Control);
        _ = await DesignWindow.DialogAsync(view);
        await DesignWindow.AcceptAsync(view, Run);
        await Interface.UntilAsync(() => !designer.Design.IsChanged);
        var table = await DesignWindow.DescribeAsync(session, Orders);
        await Assert.That(table.Checks[^1].Expression).Contains("1000");
        await Assert.That((table.Indexes.Count, table.ForeignKeys.Count)).IsEqualTo((1, 1));
    });

    /// <summary>Verifies that a table with a thousand columns only has controls for the visible ones.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task WideTablesStayQuick() => Interface.RunAsync(static async view =>
    {
        const int columns = 1000;
        const int most = 60;
        var names = new List<string>(columns);
        for (var number = 1; number <= columns; number++)
        {
            names.Add($"c{number} INTEGER");
        }

        var session = await DesignWindow.OpenAsync(view, $"CREATE TABLE wide({string.Join(", ", names)})");
        var designer = await DesignWindow.OpenStructureAsync(view, session, "wide");
        var list = Interface.Find<ItemsControl>(designer);
        await Assert.That(CountControls(list)).IsLessThan(most);
        designer.Focus(new(DesignPart.Columns, columns - 1));
        await Assert.That(NameOfFocus(view)).IsEqualTo("Name of column 1000");
        Interface.Type(view, "last_one");
        Interface.Press(view, PhysicalKey.Enter);
        await Assert.That(NameOfFocus(view)).IsEqualTo("Name of column 1001");
        await Assert.That(designer.Design.Current.Columns[columns - 1].Name).IsEqualTo("last_one");
        await Assert.That(CountControls(list)).IsLessThan(most);
    });

    /// <summary>Verifies that every size and theme shows the whole designer.</summary>
    /// <param name="width">Window width.</param>
    /// <param name="height">Window height.</param>
    /// <param name="theme">Theme.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments(640, 420, "Light")]
    [Arguments(1024, 700, "Dark")]
    [Arguments(1280, 860, "Light")]
    [Arguments(1920, 1080, "Dark")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EverythingFits(int width, int height, string theme) => Interface.RunAsync(
        settings => settings with { Theme = Enum.Parse<ThemeChoice>(theme) },
        async (application, view) =>
        {
            await Assert.That(application.Settings).IsNotNull();
            Interface.Resize(view, width, height);
            var session = await DesignWindow.OpenAsync(view, Script);
            var designer = await DesignWindow.OpenStructureAsync(view, session, Customers);
            await Assert.That(string.Join('\n', LayoutCheck.Problems(designer))).IsEmpty();
            foreach (var part in (DesignPart[])[DesignPart.Columns, DesignPart.Keys, DesignPart.References, DesignPart.Checks, DesignPart.Indexes])
            {
                designer.Open(new(part, part is DesignPart.Columns ? 1 : DesignLine.Count(designer.Design, part)));
                _ = await DesignWindow.DialogAsync(view);
                Interface.Press(view, PhysicalKey.Escape);
                await Interface.UntilAsync(() => !view.Shell.Dialogs.IsOpen);
            }

            designer.Design.Edit(null, static table => DesignEdits.RemoveColumn(table, 1));
            Interface.Press(view, PhysicalKey.S, RawInputModifiers.Control);
            _ = await DesignWindow.DialogAsync(view);
            Interface.Press(view, PhysicalKey.Escape);
            await Interface.UntilAsync(() => !view.Shell.Dialogs.IsOpen);
        });

    /// <summary>Opens the structure of the customers, renames the city column and shows the steps.</summary>
    /// <param name="view">Window content.</param>
    /// <param name="session">Source.</param>
    /// <returns>The designer.</returns>
    private static async Task<TableDesigner> RenameCityAsync(MainView view, IDataSession session)
    {
        var designer = await DesignWindow.OpenStructureAsync(view, session, Customers);
        Interface.Press(view, PhysicalKey.ArrowDown);
        Interface.Press(view, PhysicalKey.ArrowDown);
        Interface.Type(view, Town);
        await Assert.That(designer.Design.Current.Columns[City].Name).IsEqualTo(Town);
        Interface.Press(view, PhysicalKey.S, RawInputModifiers.Control);
        _ = await DesignWindow.DialogAsync(view);
        return designer;
    }

    /// <summary>Enters a row without saving it.</summary>
    /// <param name="view">Window content.</param>
    /// <param name="session">Source.</param>
    /// <param name="item">Table.</param>
    /// <returns>Completion of the entry.</returns>
    private static async Task EnterRowAsync(MainView view, IDataSession session, CatalogItem item)
    {
        var page = await TablePage.OpenAsync(view, session, item);
        page.Press(PhysicalKey.Insert);
        page.Type("1");
        page.Press(PhysicalKey.Enter);
        await Assert.That(page.Section.IsChanged).IsTrue();
    }

    /// <summary>Gives up the rows that are not saved, and waits for the dialog that follows.</summary>
    /// <param name="view">Window content.</param>
    /// <param name="next">Text of the next dialog.</param>
    /// <returns>Completion when it is open.</returns>
    private static async Task DiscardAsync(MainView view, string next)
    {
        var dialog = await DesignWindow.DialogAsync(view);
        await Assert.That(DesignWindow.Texts(dialog)).Contains("Save the changes?");
        Interface.Click(dialog, "Discard");
        await Interface.UntilAsync(() => DesignWindow.Texts(view.Shell.Dialogs).Contains(next, StringComparison.Ordinal));
    }

    /// <summary>Runs the shown steps and waits only until the dialog closes.</summary>
    /// <param name="view">Window content.</param>
    /// <returns>Completion of the steps.</returns>
    private static async Task RunAsync(MainView view)
    {
        Interface.Click(Interface.Find<DialogLayer>(view), Run);
        await Interface.UntilAsync(() => !view.Shell.Dialogs.IsOpen);
    }

    /// <summary>Counts the lines that have controls.</summary>
    /// <param name="list">Lines of the designer.</param>
    /// <returns>Number of lines.</returns>
    private static int CountControls(ItemsControl list)
    {
        var count = 0;
        foreach (var container in list.GetRealizedContainers())
        {
            count += container.IsVisible ? 1 : 0;
        }

        return count;
    }

    /// <summary>Gets the accessible name of the control with the keyboard focus.</summary>
    /// <param name="view">Window content.</param>
    /// <returns>The name, or null.</returns>
    private static string? NameOfFocus(Avalonia.Visual view) => Interface.Focused(view) is { } focused ? AutomationProperties.GetName(focused) : null;
}
