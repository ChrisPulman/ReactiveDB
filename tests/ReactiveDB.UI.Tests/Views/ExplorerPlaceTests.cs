// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Tests.Shell;
using ReactiveDB.UI.Views;
using ReactiveUI.Primitives;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Checks that the explorer keeps the place of the user when a slow catalog answers late.</summary>
public sealed class ExplorerPlaceTests
{
    /// <summary>Text that the user types in a page.</summary>
    private const string Typed = "SELECT";

    /// <summary>Default schema.</summary>
    private const string Schema = "public";

    /// <summary>First table.</summary>
    private const string Customers = "customers";

    /// <summary>Second table.</summary>
    private const string Orders = "orders";

    /// <summary>Column of a table.</summary>
    private const string Column = "id";

    /// <summary>The keyboard moves from the row that shows a running read to the first entry that was read.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task LoadingRowPassesTheKeyboardOn() => Interface.RunAsync(static async view =>
    {
        var session = await OpenAsync(view, Browse);
        var explorer = view.Shell.Explorer;
        session.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = explorer.FocusList();
        Interface.Type(view, Orders);
        Interface.Press(view, PhysicalKey.ArrowRight);
        await Interface.UntilAsync(() => explorer.Nodes[^1].Role is NodeRole.Loading);
        Interface.Press(view, PhysicalKey.ArrowRight);
        await Assert.That(explorer.List.SelectedItem).IsSameReferenceAs(explorer.Nodes[^1]);
        session.Gate.SetResult();
        await Interface.UntilAsync(() => explorer.Nodes[^1].Name == "name");
        await Assert.That(FocusFinder.IsWithin(explorer.List)).IsTrue();
        await Assert.That(explorer.Selected!.Name).IsEqualTo(Column);
        Interface.Press(view, PhysicalKey.ArrowDown);
        await Assert.That(explorer.Selected!.Name).IsEqualTo("name");
    });

    /// <summary>The keyboard moves from the row that tells that a source is empty to its first table.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task MessageRowPassesTheKeyboardOn() => Interface.RunAsync(static async view =>
    {
        List<CatalogItem> tables = [];
        var session = await OpenAsync(view, _ => tables);
        var explorer = view.Shell.Explorer;
        _ = explorer.FocusList();
        Interface.Press(view, PhysicalKey.ArrowDown);
        await Assert.That(((ExplorerNode)explorer.List.SelectedItem!).Role).IsEqualTo(NodeRole.Empty);
        tables = [new(CatalogKind.Table, Customers), new(CatalogKind.Table, Orders)];
        await view.Shell.RefreshAsync(session);
        await Assert.That(explorer.Selected!.Name).IsEqualTo(Customers);
        await Assert.That(FocusFinder.IsWithin(explorer.List)).IsTrue();
    });

    /// <summary>The entry above a failure has the keyboard while it is read again, with the key and with the button.</summary>
    /// <param name="byKey">Whether Enter is pressed on the failure, instead of a click on its button.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task RetryKeepsTheKeyboard(bool byKey) => Interface.RunAsync(async view =>
    {
        var fails = true;
        var session = await OpenAsync(view, parent => parent is { Kind: CatalogKind.Table } && fails ? throw new InvalidOperationException("The server has gone away.") : Browse(parent));
        var explorer = view.Shell.Explorer;
        _ = explorer.FocusList();
        Interface.Type(view, Orders);
        Interface.Press(view, PhysicalKey.ArrowRight);
        await Interface.UntilAsync(() => explorer.Nodes[^1].Role is NodeRole.Failure);
        fails = false;
        session.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        if (byKey)
        {
            Interface.Press(view, PhysicalKey.ArrowRight);
            Interface.Press(view, PhysicalKey.Enter);
        }
        else
        {
            Interface.Click(explorer, "Retry");
        }

        await Assert.That(explorer.Selected!.Name).IsEqualTo(Orders);
        await Assert.That(FocusFinder.IsWithin(explorer.List)).IsTrue();
        session.Gate.SetResult();
        await Interface.UntilAsync(() => explorer.Nodes[^1].Name == "name");
        await Assert.That(explorer.Selected!.Name).IsEqualTo(Orders);
        await Assert.That(FocusFinder.IsWithin(explorer.List)).IsTrue();
    });

    /// <summary>The search and the marked match stay when a slow source has opened while the user works in a page.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task LateSourceKeepsTheSearch() => Interface.RunAsync(static async view =>
    {
        var shell = view.Shell;
        shell.Search = null;
        _ = await OpenAsync(view, Browse);
        var gate = new TaskCompletionSource<IDataSession>(TaskCreationOptions.RunContinuationsAsynchronously);
        var opening = shell.Sources.OpenAsync("Opening store", _ => gate.Task, null);
        Interface.Press(view, PhysicalKey.P, RawInputModifiers.Control);
        Interface.Type(view, "ord");
        await Interface.UntilAsync(() => shell.Explorer is { IsSearching: true, Found.Count: 1 });
        var marked = shell.Explorer.Selected;
        var page = shell.Pages.Open("page", static () => new FakePage("page"));
        Interface.Type(view, Typed);
        gate.SetResult(new FakeSession("store", Browse));
        await Assert.That(await opening).IsNotNull();
        await Assert.That(shell.Explorer.IsSearching).IsTrue();
        await Assert.That(Interface.Find<TextBox>(shell.Explorer).Text).IsEqualTo("ord");
        await Assert.That(shell.Explorer.Selected).IsSameReferenceAs(marked);
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(page.View);
    });

    /// <summary>The first source is marked even when the user was busy, so that commands have a source.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task LateFirstSourceIsMarked() => Interface.RunAsync(static async view =>
    {
        var shell = view.Shell;
        var gate = new TaskCompletionSource<IDataSession>(TaskCreationOptions.RunContinuationsAsynchronously);
        var opening = shell.Sources.OpenAsync("Opening store", _ => gate.Task, null);
        _ = shell.Pages.Open("page", static () => new FakePage("page"));
        Interface.Type(view, Typed);
        var session = new FakeSession("store", Browse);
        gate.SetResult(session);
        await Assert.That(await opening).IsNotNull();
        await Assert.That(shell.Explorer.Selected?.Session).IsSameReferenceAs(session);
    });

    /// <summary>The marked table stays in its source when another connection to the same place has the same tables, so that no command changes the other one.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task RefreshStaysInTheSource() => Interface.RunAsync(static async view =>
    {
        var reads = 0;
        var first = await OpenAsync(view, BrowseChanged);
        var explorer = view.Shell.Explorer;
        var count = explorer.Nodes.Count;
        var second = new FakeSession("shop", BrowseChanged);
        await view.Shell.Sources.AddAsync(second, null);
        await Interface.UntilAsync(() => explorer.Nodes.Count == count + count);
        foreach (var session in new[] { second, first })
        {
            explorer.Select(session, new(CatalogKind.Table, Orders, Schema));
            var marked = explorer.Selected!;
            await view.Shell.RefreshAsync(session);
            await Assert.That(explorer.Nodes).DoesNotContain(marked);
            await Assert.That(explorer.Selected!.Name).IsEqualTo(Orders);
            await Assert.That(explorer.Selected.Session).IsSameReferenceAs(session);
        }

        // Only a row that has changed is replaced.
        IReadOnlyList<CatalogItem> BrowseChanged(CatalogItem? parent)
        {
            var items = Browse(parent);
            return parent is { Kind: CatalogKind.Schema } ? [items[0], items[1] with { Detail = $"{Interlocked.Increment(ref reads)} rows" }] : items;
        }
    });

    /// <summary>A source that the user has collapsed stays collapsed when its catalog changes, and shows the changes when the user expands it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task CollapsedSourceStaysCollapsed() => Interface.RunAsync(static async view =>
    {
        List<CatalogItem> tables = [new(CatalogKind.Table, Customers)];
        var session = await OpenAsync(view, _ => tables);
        var explorer = view.Shell.Explorer;
        _ = explorer.FocusList();
        Interface.Press(view, PhysicalKey.Home);
        Interface.Press(view, PhysicalKey.ArrowLeft);
        await Assert.That(explorer.Nodes.Count).IsEqualTo(1);
        tables = [new(CatalogKind.Table, Customers), new(CatalogKind.Table, Orders)];
        await view.Shell.RefreshAsync(session);
        await Assert.That(explorer.Nodes.Count).IsEqualTo(1);
        await Assert.That(explorer.Nodes[0].State.Value).IsEqualTo(NodeState.Collapsed);
        Interface.Press(view, PhysicalKey.ArrowRight);
        await Interface.UntilAsync(() => explorer.Nodes[^1].Name == Orders);
    });

    /// <summary>Enter in the search box opens the best match, but not over the work that the user has gone on with, and not the match that the user has moved to.</summary>
    /// <param name="inPage">Whether the user goes on in a page, instead of in the list of matches.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task LateSearchLeavesTheUserAlone(bool inPage) => Interface.RunAsync(async view =>
    {
        var shell = view.Shell;
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        gate.SetResult();
        shell.Search = _ => (typed, _, cancellationToken) => SearchAsync(typed, cancellationToken);
        _ = await OpenAsync(view, Browse);
        var page = shell.Pages.Open("page", static () => new FakePage("page"));
        List<string> opened = [];
        using var activated = shell.Explorer.Activated.Subscribe(node => opened.Add(node.Name));
        Interface.Press(view, PhysicalKey.P, RawInputModifiers.Control);
        Interface.Type(view, "or");
        await Interface.UntilAsync(() => shell.Explorer is { IsSearching: true, Found.Count: 1 + 1 });
        gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Interface.Type(view, "d");
        Interface.Press(view, PhysicalKey.Enter);
        if (inPage)
        {
            page.Focus();
            Interface.Type(view, "SEL");
        }
        else
        {
            Interface.Press(view, PhysicalKey.ArrowDown);
            Interface.Press(view, PhysicalKey.ArrowDown);
            await Assert.That(shell.Explorer.Selected!.Name).IsEqualTo("other");
        }

        gate.SetResult();
        await Interface.UntilAsync(() => opened.Count != 0);
        await Interface.UntilAsync(() => shell.Pages.Items.Count > 1);
        await Assert.That(string.Join(',', opened)).IsEqualTo("ord_found");
        await Assert.That(shell.Pages.Current).IsSameReferenceAs(page);
        if (inPage)
        {
            Interface.Type(view, "ECT");
            await Assert.That(((TextBox)page.View).Text).IsEqualTo(Typed);
        }
        else
        {
            await Assert.That(FocusFinder.IsWithin(shell.Explorer.List)).IsTrue();
        }

        async IAsyncEnumerable<CatalogItem> SearchAsync(string typed, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await gate.Task.WaitAsync(cancellationToken);
            yield return new(CatalogKind.Table, $"{typed}_found", Schema);
            yield return new(CatalogKind.Table, "other", Schema);
        }
    });

    /// <summary>Shift+F10 and the menu key open one menu for the marked entry, whose entries work with the keyboard.</summary>
    /// <param name="key">Key.</param>
    /// <param name="modifiers">Modifiers.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(PhysicalKey.F10, RawInputModifiers.Shift)]
    [Arguments(PhysicalKey.ContextMenu, RawInputModifiers.None)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task KeysOpenOneMenu(PhysicalKey key, RawInputModifiers modifiers) => Interface.RunAsync(async view =>
    {
        _ = await OpenAsync(view, Browse);
        var explorer = view.Shell.Explorer;
        List<string> requests = [];
        var (opened, chosen) = (0, 0);
        explorer.Commands = node =>
        {
            requests.Add(node.Name);
            var item = new MenuItem { Header = "Count" };
            item.Click += (_, _) => chosen++;
            return [item];
        };
        using var activated = explorer.Activated.Subscribe(_ => opened++);
        _ = explorer.FocusList();
        Interface.Type(view, Orders);
        Interface.Press(view, key, modifiers);
        await Assert.That(string.Join(',', requests)).IsEqualTo(Orders);
        Interface.Press(view, PhysicalKey.ArrowDown);
        Interface.Press(view, PhysicalKey.Enter);
        await Assert.That(chosen).IsEqualTo(1);
        await Assert.That(opened).IsEqualTo(0);
        Interface.Press(view, PhysicalKey.F10);
        await Assert.That(requests.Count).IsEqualTo(1);
        await Assert.That(FocusFinder.IsWithin(explorer.List)).IsTrue();
    });

    /// <summary>The menu opens also when Shift is released before F10.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task MenuOpensAfterAnEarlyShift() => Interface.RunAsync(static async view =>
    {
        _ = await OpenAsync(view, Browse);
        var requests = 0;
        view.Shell.Explorer.Commands = _ =>
        {
            requests++;
            return [new MenuItem { Header = "Count" }];
        };
        _ = view.Shell.Explorer.FocusList();
        var window = TopLevel.GetTopLevel(view)!;
        window.KeyPressQwerty(PhysicalKey.F10, RawInputModifiers.Shift);
        window.KeyReleaseQwerty(PhysicalKey.F10, RawInputModifiers.None);
        await Assert.That(requests).IsEqualTo(1);
    });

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

    /// <summary>Lists two tables with two columns.</summary>
    /// <param name="parent">Entry, or null for the source.</param>
    /// <returns>Entries.</returns>
    private static IReadOnlyList<CatalogItem> Browse(CatalogItem? parent) => parent switch
    {
        null => [new(CatalogKind.Schema, Schema)],
        { Kind: CatalogKind.Schema } => [new(CatalogKind.Table, Customers, Schema), new(CatalogKind.Table, Orders, Schema)],
        { Kind: CatalogKind.Table } => [new(CatalogKind.Column, Column, Schema) { Owner = parent.Name }, new(CatalogKind.Column, "name", Schema) { Owner = parent.Name }],
        _ => [],
    };
}
