// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Tests.Shell;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Checks the tree of sources with real keys.</summary>
public sealed class ExplorerTests
{
    /// <summary>Default schema.</summary>
    private const string Schema = "public";

    /// <summary>First table.</summary>
    private const string Customers = "customers";

    /// <summary>Second table.</summary>
    private const string Orders = "orders";

    /// <summary>Rows of the first table.</summary>
    private const int CustomerRows = 1200;

    /// <summary>Tables of a large schema.</summary>
    private const int ManyTables = 500;

    /// <summary>The default schema expands by itself, and other schemas wait for the user.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DefaultSchemaExpands() => Interface.RunAsync(static async view =>
    {
        await OpenAsync(view, Browse);
        await Assert.That(Names(view)).IsEqualTo("shop|archive|public|customers|orders");
        var row = Interface.Find<ListBoxItem>(view.Shell.Explorer, static item => item.DataContext is ExplorerNode { Name: Customers });
        await Assert.That(AutomationProperties.GetName(row)).IsEqualTo("customers, table, 1,200 rows, 2 columns, collapsed, level 3");
    });

    /// <summary>A source below others that fill the list is scrolled into view with its entries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task NewSourceIsScrolledIntoView() => Interface.RunAsync(static async view =>
    {
        _ = await OpenAsync(view, static parent => parent is null ? ManyTableItems() : []);
        _ = await OpenAsync(view, Browse);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var list = view.Shell.Explorer.List;
        await Assert.That(IsVisible("shop")).IsTrue();
        await Assert.That(IsVisible(Customers)).IsTrue();
        await Assert.That(IsVisible(Orders)).IsTrue();

        bool IsVisible(string name)
        {
            foreach (var container in list.GetRealizedContainers())
            {
                var top = container.TranslatePoint(default, list)?.Y ?? -1;
                if (container.DataContext is ExplorerNode node && node.Name == name && top >= 0 && top + container.Bounds.Height <= list.Bounds.Height)
                {
                    return true;
                }
            }

            return false;
        }

        static List<CatalogItem> ManyTableItems()
        {
            var tables = new List<CatalogItem>();
            for (var index = 0; index < ManyTables; index++)
            {
                tables.Add(new(CatalogKind.Table, $"table {index}", Schema));
            }

            return tables;
        }
    });

    /// <summary>Commands act on a pressed entry, also when it kept the keyboard while another page was shown.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PressedEntryIsUsedAgain() => Interface.RunAsync(static async view =>
    {
        _ = await OpenAsync(view, Browse);
        var row = Interface.Find<ExplorerRow>(view, static row => row.DataContext is ExplorerNode { Name: Customers });
        Interface.Click(row);
        await Assert.That(view.Shell.UsesExplorer).IsTrue();
        view.Shell.UsesExplorer = false;

        // The other button is no double click, which would open the table.
        Interface.Click(row, MouseButton.Right);
        await Assert.That(view.Shell.UsesExplorer).IsTrue();
    });

    /// <summary>Scrolling the explorer does not change what keys act on, because the keyboard stays in the page.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ScrollingKeepsTheKeysInThePage() => Interface.RunAsync(static async view =>
    {
        var session = await OpenAsync(view, static parent => parent is null ? Array.ConvertAll(new int[ManyTables], static _ => new CatalogItem(CatalogKind.Table, Customers, Schema)) : []);
        view.Shell.Pages.Open("page", () => new FakePage("page", session)).Focus();
        await Assert.That(view.Shell.UsesExplorer).IsFalse();
        Interface.Click(Interface.Find<ScrollBar>(view.Shell.Explorer, static bar => bar is { IsEffectivelyVisible: true, Orientation: Orientation.Vertical }));
        await Assert.That(view.Shell.Explorer.IsKeyboardFocusWithin).IsFalse();
        await Assert.That(view.Shell.UsesExplorer).IsFalse();
    });

    /// <summary>The only table of the default schema is not the only table of a source whose other schemas were not read yet.</summary>
    /// <param name="hasOther">Whether the source has another schema.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task UnreadSchemasCanHoldMoreTables(bool hasOther) => Interface.RunAsync(async view =>
    {
        var session = await OpenAsync(view, parent => parent switch
        {
            null when hasOther => [new(CatalogKind.Schema, "archive"), new(CatalogKind.Schema, Schema)],
            null => [new(CatalogKind.Schema, Schema)],
            { Name: Schema } => [new(CatalogKind.Table, Customers, Schema)],
            _ => [],
        });
        await Assert.That(view.Shell.Explorer.OnlyRelation(session)?.Name).IsEqualTo(hasOther ? null : Customers);
    });

    /// <summary>Arrow keys expand, enter and leave entries, letters find them and Enter opens them.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task KeysMoveThroughTree() => Interface.RunAsync(static async view =>
    {
        await OpenAsync(view, Browse);
        var explorer = view.Shell.Explorer;
        _ = explorer.FocusList();
        Interface.Type(view, "cust");
        await Assert.That(explorer.Selected!.Name).IsEqualTo(Customers);
        Interface.Press(view, PhysicalKey.ArrowRight);
        await Interface.UntilAsync(() => Names(view).Contains("id|", StringComparison.Ordinal));
        Interface.Press(view, PhysicalKey.ArrowRight);
        await Assert.That(explorer.Selected!.Name).IsEqualTo("id");
        Interface.Press(view, PhysicalKey.ArrowLeft);
        await Assert.That(explorer.Selected!.Name).IsEqualTo(Customers);
        Interface.Press(view, PhysicalKey.ArrowLeft);
        await Assert.That(Names(view)).DoesNotContain("id|");
        Interface.Press(view, PhysicalKey.ArrowDown);
        await Assert.That(explorer.Selected!.Name).IsEqualTo(Orders);
        CommandTarget? opened = null;
        view.Shell.TableSections.Clear();
        view.Shell.Commands.Register(new AppCommand("query-rows", "Query rows", CommandGroup.Rows, Open) { Places = CommandPlaces.Activate });
        Interface.Press(view, PhysicalKey.Enter);
        await Assert.That(opened!.Name).IsEqualTo(Orders);

        void Open(CommandTarget target) => opened = target;
    });

    /// <summary>F2 and Delete run the commands that a feature registers for them, with the selected entry.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RenameAndDropKeysRunCommands() => Interface.RunAsync(static async view =>
    {
        await OpenAsync(view, Browse);
        _ = view.Shell.Explorer.FocusList();
        Interface.Type(view, "ord");
        var used = new List<string>();
        Interface.Press(view, PhysicalKey.F2);
        await Assert.That(used).IsEmpty();
        view.Shell.Commands.Register(
            new AppCommand(CommandIds.Rename, "Rename…", CommandGroup.Design, target => used.Add($"rename {target.Name}")),
            new AppCommand(CommandIds.Drop, "Drop…", CommandGroup.Design, target => used.Add($"drop {target.Name}")));
        Interface.Press(view, PhysicalKey.F2);
        Interface.Press(view, PhysicalKey.Delete);
        await Assert.That(string.Join(',', used)).IsEqualTo("rename orders,drop orders");
    });

    /// <summary>A refresh keeps the expanded entries, the selection and the scroll position.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RefreshKeepsState() => Interface.RunAsync(static async view =>
    {
        var added = false;
        var session = await OpenAsync(view, parent => parent switch
        {
            null => [new(CatalogKind.Schema, Schema)],
            { Kind: CatalogKind.Schema } => Tables(added),
            _ => [new(CatalogKind.Column, "id", Schema, "INTEGER") { Owner = parent.Name }],
        });
        var explorer = view.Shell.Explorer;
        _ = explorer.FocusList();
        Interface.Type(view, "table 300");
        Interface.Press(view, PhysicalKey.ArrowRight);
        await Interface.UntilAsync(() => explorer.Nodes[explorer.List.SelectedIndex + 1].Name == "id");
        var scroll = Interface.Find<ScrollViewer>(explorer.List);
        var (offset, count) = (scroll.Offset, explorer.Nodes.Count);
        added = true;
        await explorer.RefreshAsync(session);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        await Assert.That(explorer.Nodes.Count).IsEqualTo(count + 1);
        await Assert.That(explorer.Selected!.Name).IsEqualTo("table 300");
        await Assert.That(explorer.Nodes[explorer.List.SelectedIndex + 1].Name).IsEqualTo("id");
        await Assert.That(scroll.Offset).IsEqualTo(offset);
        await Assert.That(scroll.Offset.Y).IsGreaterThan(0);
        await Assert.That(Interface.Focused(view)).IsNotNull();

        static List<CatalogItem> Tables(bool added)
        {
            var tables = new List<CatalogItem>();
            for (var index = 0; index < ManyTables; index++)
            {
                tables.Add(new(CatalogKind.Table, $"table {index}", Schema));
            }

            if (added)
            {
                tables.Add(new(CatalogKind.Table, "table new", Schema));
            }

            return tables;
        }
    });

    /// <summary>A slow entry shows that it is loading, and a failed one can be tried again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FailedEntryCanBeRetried() => Interface.RunAsync(static async view =>
    {
        var fails = true;
        var session = await OpenAsync(view, parent => parent switch
        {
            null => [new(CatalogKind.Schema, Schema)],
            { Kind: CatalogKind.Schema } => [new(CatalogKind.Table, Customers, Schema)],
            _ when fails => throw new InvalidOperationException("The server has gone away."),
            _ => [new(CatalogKind.Column, "id", Schema)],
        });
        var explorer = view.Shell.Explorer;
        session.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = explorer.FocusList();
        Interface.Type(view, Customers);
        Interface.Press(view, PhysicalKey.ArrowRight);
        await Interface.UntilAsync(() => explorer.Nodes[^1].Role is NodeRole.Loading);
        session.Gate.SetResult();
        await Interface.UntilAsync(() => explorer.Nodes[^1].Role is NodeRole.Failure);
        await Assert.That(explorer.Nodes[^1].Name).Contains("gone away");
        fails = false;
        Interface.Click(explorer, "Retry");
        await Interface.UntilAsync(() => explorer.Nodes[^1].Name == "id");
    });

    /// <summary>The search box filters loaded entries, asks the source when it can search, and Escape returns to the tree.</summary>
    /// <param name="searches">Whether the source can search.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SearchFindsEntries(bool searches) => Interface.RunAsync(async view =>
    {
        var shell = view.Shell;
        shell.Search = searches ? static _ => Search : null;
        await OpenAsync(view, Browse);
        Interface.Press(view, PhysicalKey.P, RawInputModifiers.Control);
        Interface.Type(view, "order");
        await Interface.UntilAsync(() => shell.Explorer.IsSearching && shell.Explorer.Found.Count != 0);
        await Assert.That(shell.Explorer.Found[0].Name).IsEqualTo(searches ? "order_id" : Orders);
        Interface.Press(view, PhysicalKey.ArrowDown);
        await Assert.That(shell.Explorer.Selected).IsNotNull();
        Interface.Press(view, PhysicalKey.P, RawInputModifiers.Control);
        Interface.Press(view, PhysicalKey.Escape);
        await Assert.That(shell.Explorer.IsSearching).IsFalse();

        static async IAsyncEnumerable<CatalogItem> Search(string text, int limit, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.Yield();
            cancellationToken.ThrowIfCancellationRequested();
            yield return new(CatalogKind.Column, $"{text}_id", Schema, $"first {limit}") { Owner = "lines" };
        }
    });

    /// <summary>The context menu belongs to the entry under the pointer.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ContextMenuUsesItsRow() => Interface.RunAsync(static async view =>
    {
        await OpenAsync(view, Browse);
        var row = Interface.Find<ExplorerRow>(view, static row => row.DataContext is ExplorerNode { Name: Orders });
        Interface.Click(row, MouseButton.Right);
        await Assert.That(view.Shell.Explorer.Selected!.Name).IsEqualTo(Orders);
        var menu = view.Shell.Commands.ContextMenu(view.Shell.Target with { Item = view.Shell.Explorer.Selected.Item });
        await Assert.That(menu.Exists(static item => item is MenuItem { Header: "Query rows" })).IsTrue();
        await Assert.That(menu.Exists(static item => item is MenuItem { Header: "shop" })).IsTrue();
        await Assert.That(menu.Exists(static item => item is MenuItem { Header: "Close page" })).IsFalse();
    });

    /// <summary>The number of rows that a server only estimates is not shown like a counted one.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EstimatesAreNamed() => Interface.RunAsync(static async view =>
    {
        await using var session = new FakeSession("shop", static _ => []);
        using var counted = new ExplorerNode(session, new(CatalogKind.Table, Customers, Schema, "InnoDB") { Rows = CustomerRows }, 1);
        using var estimated = new ExplorerNode(session, new(CatalogKind.Table, Customers, Schema, "InnoDB") { Rows = CustomerRows, IsEstimate = true }, 1);
        await Assert.That(NodeText.Detail(estimated)).IsEqualTo($"about {NodeText.Detail(counted)}");
        await Assert.That(NodeText.Accessible(estimated)).Contains("about ");
    });

    /// <summary>After a right-click, keys act on the entry that is marked in the explorer and not on the page of another source.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RightClickDecidesAboutTheSourceOfKeys() => Interface.RunAsync(static async view =>
    {
        var shop = await OpenAsync(view, Browse);
        var office = new FakeSession("office", Browse);
        await view.Shell.Sources.AddAsync(office, null);
        var page = view.Shell.Pages.Open("page", () => new FakePage("page", office));
        page.Focus();
        await Assert.That(view.Shell.Target.Session).IsSameReferenceAs(office);

        var row = Interface.Find<ExplorerRow>(view, node => node.DataContext is ExplorerNode { Item: null } source && ReferenceEquals(source.Session, shop));
        Interface.Click(row, MouseButton.Right);
        Interface.Press(view, PhysicalKey.Escape);
        await Assert.That(view.Shell.Explorer.Selected!.Session).IsSameReferenceAs(shop);
        await Assert.That(view.Shell.Target.Session).IsSameReferenceAs(shop);
    });

    /// <summary>Returns the entries of the test source.</summary>
    /// <param name="parent">Entry, or null for the source.</param>
    /// <returns>Entries.</returns>
    private static IReadOnlyList<CatalogItem> Browse(CatalogItem? parent) => parent switch
    {
        null => [new(CatalogKind.Schema, "archive"), new(CatalogKind.Schema, Schema)],
        { Name: Schema } => [new(CatalogKind.Table, Customers, Schema, "2 columns") { Rows = CustomerRows }, new(CatalogKind.Table, Orders, Schema)],
        { Kind: CatalogKind.Table } => [new(CatalogKind.Column, "id", Schema, "INTEGER") { Owner = parent.Name, Traits = ColumnTraits.PrimaryKey }, new(CatalogKind.Column, "name", Schema, "VARCHAR")],
        _ => [],
    };

    /// <summary>Opens a source and waits for its entries.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="browse">Entries.</param>
    /// <returns>The source.</returns>
    private static async Task<FakeSession> OpenAsync(MainView view, Func<CatalogItem?, IReadOnlyList<CatalogItem>> browse)
    {
        var session = new FakeSession("shop", browse);
        await view.Shell.Sources.AddAsync(session, null);
        await Interface.UntilAsync(() => view.Shell.Explorer.Nodes.Count > 1);
        return session;
    }

    /// <summary>Joins the names of all visible entries.</summary>
    /// <param name="view">Main view.</param>
    /// <returns>Names.</returns>
    private static string Names(MainView view)
    {
        var names = new List<string>();
        foreach (var node in view.Shell.Explorer.Nodes)
        {
            names.Add(node.Name);
        }

        return string.Join('|', names);
    }
}
