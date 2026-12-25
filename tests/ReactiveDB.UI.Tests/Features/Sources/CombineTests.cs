// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Hub;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Features.Transfer;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Sources;

namespace ReactiveDB.UI.Tests.Features.Sources;

/// <summary>Tests combining tables of several sources with real key presses.</summary>
public sealed class CombineTests
{
    /// <summary>Table of the SQLite database.</summary>
    private const string Orders = "orders";

    /// <summary>Name given to the file.</summary>
    private const string Buyers = "buyers";

    /// <summary>Command that changes the selection.</summary>
    private const string Change = "change-combined";

    /// <summary>Table that both the user and a source create.</summary>
    private const string Notes = "notes";

    /// <summary>New name of the orders.</summary>
    private const string Sales = "sales";

    /// <summary>What the page tells about the orders after a query.</summary>
    private const string LatestRows = "2 rows read by the latest query";

    /// <summary>Accessible name of the input for the name of a table.</summary>
    private const string NameInput = "Name in queries";

    /// <summary>Query that uses both sources.</summary>
    private const string Join = "SELECT count(*) FROM orders JOIN buyers ON buyers.id = orders.buyer";

    /// <summary>Tables are selected and named with the keyboard, queried together, loaded into memory and removed with their source.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TablesAreCombined() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var (relational, file) = await OpenAsync(view, directory);
        var hub = await CombineAsync(view);
        await Assert.That(hub.Tables.Count).IsEqualTo(1 + 1);
        await Assert.That(await SessionReader.TextAsync(hub, Join)).IsEqualTo("2");
        await Interface.UntilAsync(() => view.Shell.Work.Latest.Value.Text.Contains("2 rows of orders", StringComparison.Ordinal));
        _ = view.Shell.OpenSource(hub);
        await Interface.UntilAsync(() => HasText(view, LatestRows));
        await Assert.That(LayoutCheck.Problems(view)).IsEmpty();

        var table = new CatalogItem(CatalogKind.Table, Orders, NativeNames.DefaultSchema);
        await Assert.That(CanLoad(view, relational, table)).IsFalse();
        await Assert.That(CanLoad(view, hub, table)).IsTrue();
        var loading = view.Shell.Commands.RunAsync(view.Shell.Commands.Find("load-combined")!, new(view.Shell, hub, table));
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        await Assert.That(HasText(view, "orders has 2 rows and needs about")).IsTrue();
        Interface.Click(view.Shell.Dialogs, "Load into memory");
        await loading;
        await Assert.That(view.Shell.Work.Latest.Value.Text).IsEqualTo("Loaded 2 rows of orders into memory.");
        await Interface.UntilAsync(() => HasText(view, "Loaded into memory."));
        await view.Shell.Commands.RunAsync(view.Shell.Commands.Find("unload-combined")!, new(view.Shell, hub, table));
        await Interface.UntilAsync(() => !HasText(view, "Loaded into memory."));
        _ = await hub.LoadAsync(hub.Find(Orders)!, new Progress<long>(), CancellationToken.None);

        // A copy in memory stays usable after its source closes. The user is told what happens to every table.
        await Assert.That(await view.Shell.Sources.CloseAsync(file)).IsTrue();
        await Assert.That(hub.Tables.Count).IsEqualTo(1);
        await Assert.That(view.Shell.Work.Latest.Value.Text).IsEqualTo("combined 1 no longer contains buyers, because its source was closed or detached.");
        await Assert.That(await view.Shell.Sources.CloseAsync(relational)).IsTrue();
        await Assert.That(hub.Tables).IsEmpty();
        await Assert.That(view.Shell.Work.Latest.Value.Text).IsEqualTo("combined 1 keeps the copy of orders in memory.");
        await Assert.That(await SessionReader.TextAsync(hub, "SELECT count(*) FROM orders")).IsEqualTo("2");
    });

    /// <summary>The question about the needed memory takes no key when the user has continued with something else while the table was measured.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LateQuestionTakesNoKey() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var shell = view.Shell;
        _ = await OpenAsync(view, directory);
        var hub = await CombineAsync(view);
        using var typing = Interface.ContinueDuring(shell, "Measuring orders");
        var loading = shell.Commands.RunAsync(shell.Commands.Find("load-combined")!, new(shell, hub, new(CatalogKind.Table, Orders, NativeNames.DefaultSchema)));
        await FormKeys.StaysAsync(view, "Load orders into memory?");
        Interface.Click(shell.Dialogs, "Cancel");
        await loading;
        await Assert.That(hub.IsLoaded(hub.Find(Orders)!)).IsFalse();
    });

    /// <summary>The selected table of the page stays selected when tables above it appear, get a name or disappear, and Enter opens it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PageKeepsItsTable() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var (relational, file) = await OpenAsync(view, directory);
        var hub = await CombineAsync(view);
        _ = view.Shell.OpenSource(hub);
        await Interface.UntilAsync(() => HasText(view, "No rows read yet."));
        var list = Interface.Find<ListBox>(view, static list => AutomationProperties.GetName(list) == "Combined tables");
        await Assert.That(list.SelectedIndex).IsEqualTo(0);
        list.SelectedItem = hub.Find(Orders);
        _ = list.ContainerFromIndex(list.SelectedIndex)!.Focus();
        _ = await SessionReader.TextAsync(relational, $"CREATE TABLE {Notes}(id INTEGER)");
        HubChoice buyers = new(file, hub.Find(Buyers)!.Origin.Item, Buyers);
        HubChoice orders = new(relational, hub.Find(Orders)!.Origin.Item, Orders);
        HubChoice notes = new(relational, orders.Item with { Name = Notes }, Notes);
        await hub.SelectAsync([notes, buyers, orders], CancellationToken.None);
        await Interface.UntilAsync(() => list.ItemCount == hub.Tables.Count);
        await Assert.That(list.SelectedItem).IsSameReferenceAs(hub.Find(Orders));
        await Assert.That(await SessionReader.TextAsync(hub, "SELECT count(*) FROM orders")).IsEqualTo("2");
        await Interface.UntilAsync(() => HasText(view, LatestRows));
        await Assert.That(AutomationProperties.GetName(list.ContainerFromIndex(list.SelectedIndex)!)).Contains(LatestRows);

        // A new name makes another table of it, which still has the same rows.
        await hub.SelectAsync([notes, buyers, orders with { Name = Sales }], CancellationToken.None);
        await Interface.UntilAsync(() => list.SelectedItem is HubTable { Name: Sales });
        await Assert.That(await view.Shell.Sources.CloseAsync(file)).IsTrue();
        await Interface.UntilAsync(() => list.ItemCount == hub.Tables.Count);
        await Assert.That(list.SelectedItem).IsSameReferenceAs(hub.Find(Sales));
        await Assert.That(list.IsKeyboardFocusWithin).IsTrue();
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => view.Shell.Pages.Current is { Item.Name: Sales });
    });

    /// <summary>The selection is changed in the same dialog, which explains names that cannot be used.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SelectionIsChanged() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        _ = await OpenAsync(view, directory);
        var hub = await CombineAsync(view);
        var changing = view.Shell.Commands.RunAsync(view.Shell.Commands.Find(Change)!, new(view.Shell, hub));
        await SelectAsync(view, Buyers);
        await Assert.That(Box(view, NameInput).Text).IsEqualTo(Buyers);
        Rename(view, Orders);
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => HasText(view, "Another table is already named orders"));
        Rename(view, "select");
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => HasText(view, "'select' is a word of SQL"));
        Rename(view, "people");
        Interface.Press(view, PhysicalKey.Enter);
        await changing;
        await Assert.That(await SessionReader.TextAsync(hub, "SELECT count(*) FROM people")).IsEqualTo("3");
    });

    /// <summary>Tables that the source does not list any more stay selected with a remark, instead of being lost when the dialog closes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SelectionKeepsWhatIsNotFound() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var (relational, _) = await OpenAsync(view, directory);
        var hub = await CombineAsync(view);
        _ = await SessionReader.TextAsync(relational, "ALTER TABLE orders RENAME TO old_orders");
        var changing = view.Shell.Commands.RunAsync(view.Shell.Commands.Find(Change)!, new(view.Shell, hub));
        await Interface.UntilAsync(() => HasText(view, "as orders, not found in the source"));
        await Assert.That(LayoutCheck.Problems(view)).IsEmpty();
        Interface.Press(view, PhysicalKey.Enter);
        await changing;
        await Assert.That(hub.Tables.Count).IsEqualTo(1 + 1);
    });

    /// <summary>A table that the user created in the combined source keeps its name when another table with this name is selected.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OwnTablesAreNotReplaced() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var (relational, _) = await OpenAsync(view, directory);
        var hub = await CombineAsync(view);
        _ = await SessionReader.TextAsync(hub, $"CREATE TABLE {Notes}(id INTEGER)");
        _ = await SessionReader.TextAsync(relational, $"CREATE TABLE {Notes}(id INTEGER); INSERT INTO {Notes} VALUES (1)");
        var changing = view.Shell.Commands.RunAsync(view.Shell.Commands.Find(Change)!, new(view.Shell, hub));
        await SelectAsync(view, Notes);
        Interface.Press(view, PhysicalKey.Space);
        Interface.Press(view, PhysicalKey.Enter);
        await changing;
        await Assert.That(await SessionReader.TextAsync(hub, $"SELECT count(*) FROM {Notes}")).IsEqualTo("0");
        await Assert.That(hub.Tables[0].Origin.Item.Name).IsEqualTo(Notes);
        await Assert.That(await SessionReader.TextAsync(hub, $"SELECT count(*) FROM {hub.Tables[0].Name}")).IsEqualTo("1");
    });

    /// <summary>A row that has the keyboard but is not selected keeps it while the tables of another source appear.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task NewTablesLeaveTheKeyboardInTheList() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        const int all = 4;
        _ = await OpenAsync(view, directory);
        var combining = view.Shell.Commands.RunAsync("combine-sources");
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        var combine = Interface.Find<CombineView>(view.Shell.Dialogs);
        await Interface.UntilAsync(() => combine.Shown.Count == all);
        var list = Interface.Find<ListBox>(combine);
        _ = Box(view, "Find a table").Focus();
        Interface.Press(view, PhysicalKey.Tab);
        await Assert.That(list.IsKeyboardFocusWithin).IsTrue();
        await Assert.That(list.SelectedItem).IsNull();
        combine.AddTables(combine.Shown[0], [], string.Empty);
        Interface.Press(view, PhysicalKey.ArrowDown);
        await Assert.That(list.SelectedItem).IsSameReferenceAs(combine.Shown[1]);
        Interface.Press(view, PhysicalKey.Escape);
        await combining;
    });

    /// <summary>A name can be typed while the tables of another source appear.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task NewTablesLeaveTheNameAlone() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        _ = await OpenAsync(view, directory);
        var hub = await CombineAsync(view);
        var changing = view.Shell.Commands.RunAsync(view.Shell.Commands.Find(Change)!, new(view.Shell, hub));
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        var combine = Interface.Find<CombineView>(view.Shell.Dialogs);
        await Interface.UntilAsync(() => HasText(view, "Files, 1 table") && HasText(view, "SQLite, 1 table"));
        await SelectAsync(view, Buyers);
        var source = combine.Shown[0];
        Rename(view, "peo");
        combine.AddTables(source, [], string.Empty);
        Interface.Type(view, "ple");
        await Assert.That(Box(view, NameInput).Text).IsEqualTo("people");
        Interface.Press(view, PhysicalKey.Enter);
        await changing;
        await Assert.That(await SessionReader.TextAsync(hub, "SELECT count(*) FROM people")).IsEqualTo("3");
    });

    /// <summary>The row of a source tells how many tables it has, although it was visible before they were known.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task VisibleSourceShowsItsTables() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        const string Known = "SQLite, all tables known";
        _ = await OpenAsync(view, directory);
        var hub = await CombineAsync(view);
        var changing = view.Shell.Commands.RunAsync(view.Shell.Commands.Find(Change)!, new(view.Shell, hub));
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        var combine = Interface.Find<CombineView>(view.Shell.Dialogs);
        var list = Interface.Find<ListBox>(combine);
        list.UpdateLayout();
        var (source, row) = (combine.Shown[0], list.ContainerFromIndex(0));
        source.Remark = Known;
        combine.AddTables(source, [], string.Empty);
        list.UpdateLayout();
        await Assert.That(list.ContainerFromIndex(0)).IsSameReferenceAs(row);
        await Assert.That(HasText(view, Known)).IsTrue();
        await Assert.That(Avalonia.Automation.AutomationProperties.GetName(row!)).EndsWith(Known);
        Interface.Press(view, PhysicalKey.Escape);
        await changing;
    });

    /// <summary>Reports whether the menu of a table offers a copy in memory.</summary>
    /// <param name="view">Application view.</param>
    /// <param name="session">Source of the table.</param>
    /// <param name="table">Table.</param>
    /// <returns>Whether the menu has the command.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool CanLoad(MainView view, IDataSession session, CatalogItem table) =>
        view.Shell.Commands.ContextMenu(new(view.Shell, session, table)).Exists(static item => item is MenuItem { Header: "Load into memory…" });

    /// <summary>Opens a database and a file.</summary>
    /// <param name="view">Application view.</param>
    /// <param name="directory">Folder.</param>
    /// <returns>Both sources.</returns>
    private static async Task<(IDataSession Relational, IDataSession File)> OpenAsync(MainView view, TemporaryDirectory directory)
    {
        var path = directory.File("shop.db");
        await using (var session = await SourceFactory.OpenSqliteAsync(path, true, CancellationToken.None))
        {
            _ = await SessionReader.TextAsync(session, "CREATE TABLE orders(id INTEGER PRIMARY KEY, buyer INTEGER); INSERT INTO orders VALUES (1, 1), (2, 3)");
        }

        var file = directory.File("customers.csv");
        await File.WriteAllTextAsync(file, "id,name\n1,Ann\n2,Bob\n3,Eve\n");
        await view.Shell.Sources.OpenPathsAsync([path, file]);
        return (view.Shell.Sources.Items[0], view.Shell.Sources.Items[1]);
    }

    /// <summary>Combines both tables with the dialog.</summary>
    /// <param name="view">Application view.</param>
    /// <returns>Combined sources.</returns>
    private static async Task<HubSession> CombineAsync(MainView view)
    {
        var combining = view.Shell.Commands.RunAsync("combine-sources");
        await SelectAsync(view, Orders);
        Interface.Press(view, PhysicalKey.Space);
        await SelectAsync(view, "customers");
        Interface.Press(view, PhysicalKey.Space);
        Rename(view, Buyers);
        await Assert.That(LayoutCheck.Problems(view)).IsEmpty();
        Interface.Press(view, PhysicalKey.Enter);
        await combining;
        return (HubSession)view.Shell.Sources.Items[^1];
    }

    /// <summary>Finds a table with the search box and moves the keyboard to it.</summary>
    /// <param name="view">Application view.</param>
    /// <param name="name">Table.</param>
    /// <returns>Completion after the table is selected.</returns>
    private static async Task SelectAsync(MainView view, string name)
    {
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        var combine = Interface.Find<CombineView>(view.Shell.Dialogs);
        var search = Box(view, "Find a table");
        _ = search.Focus();
        search.SelectAll();
        Interface.Type(view, name);
        await Interface.UntilAsync(() => combine.Shown is [_, { Item: not null }]);
        Interface.Press(view, PhysicalKey.Tab);
        Interface.Press(view, PhysicalKey.ArrowDown);
        await Assert.That(Interface.Find<ListBox>(combine).SelectedItem).IsSameReferenceAs(combine.Shown[1]);
    }

    /// <summary>Changes the name of the selected table.</summary>
    /// <param name="view">Application view.</param>
    /// <param name="name">New name.</param>
    private static void Rename(MainView view, string name)
    {
        var box = Box(view, NameInput);
        _ = box.Focus();
        box.SelectAll();
        Interface.Type(view, name);
    }

    /// <summary>Finds a named input of a dialog.</summary>
    /// <param name="view">Application view.</param>
    /// <param name="name">Name of the input.</param>
    /// <returns>The input.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static TextBox Box(MainView view, string name) => Interface.Find<TextBox>(view.Shell.Dialogs, box => AutomationProperties.GetName(box) == name);

    /// <summary>Reports whether the window shows a text.</summary>
    /// <param name="view">Application view.</param>
    /// <param name="text">Part of the text.</param>
    /// <returns>Whether it is visible.</returns>
    private static bool HasText(MainView view, string text)
    {
        foreach (var visual in view.GetVisualDescendants())
        {
            if (visual is TextBlock { IsEffectivelyVisible: true, Text: { } shown } && shown.Contains(text, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
