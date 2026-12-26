// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Shell;

/// <summary>Checks that a source which needs time to close leaves the user where the user works.</summary>
public sealed class ClosingSourceTests
{
    /// <summary>Schema of the tables.</summary>
    private const string Schema = "public";

    /// <summary>Source that closes.</summary>
    private const string West = "west";

    /// <summary>Source that stays open.</summary>
    private const string East = "east";

    /// <summary>First page of the source that closes.</summary>
    private const string First = "first";

    /// <summary>Second page of the source that closes.</summary>
    private const string Second = "second";

    /// <summary>Page that stays open.</summary>
    private const string Third = "third";

    /// <summary>Table that the user marks in the explorer.</summary>
    private const string Orders = "orders";

    /// <summary>Letters that the user types while a source closes.</summary>
    private const string Typed = "abc";

    /// <summary>Width at which the explorer covers the pages.</summary>
    private const double NarrowWidth = 700;

    /// <summary>Height of the narrow window.</summary>
    private const double NarrowHeight = 600;

    /// <summary>All pages of a source leave at once, so that the user does not go on in one that closes a moment later. A page that fails does not keep the source open.</summary>
    /// <param name="fails">Whether the first page ends with a problem.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PagesOfASourceLeaveTogether(bool fails) => Interface.RunAsync(async view =>
    {
        var shell = view.Shell;
        var (west, east) = await OpenBothAsync(view);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = shell.Pages.Open(First, () => new FakePage(First, west) { Closing = gate, Failure = fails ? new IOException("The drive is gone.") : null });
        var second = shell.Pages.Open(Second, () => new FakePage(Second, west) { Closing = gate });
        var third = shell.Pages.Open(Third, () => new FakePage(Third, east));
        shell.Pages.Activate(first);
        var closing = shell.Sources.CloseAsync(west);
        await Interface.UntilAsync(() => shell.Pages.Items.Count < 1 + 1 + 1);
        await Assert.That(shell.Pages.Items.Count).IsEqualTo(1);
        await Assert.That(second.IsDisposed).IsTrue();
        await Assert.That(shell.Pages.Current).IsSameReferenceAs(third);
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(third.View);
        Interface.Type(view, Typed);
        gate.SetResult();
        await Assert.That(await closing).IsTrue();
        await Assert.That(((TextBox)third.View).Text).IsEqualTo(Typed);
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(third.View);
        await Assert.That(shell.Work.Latest.Value.IsError).IsEqualTo(fails);
    });

    /// <summary>A page that becomes active by itself does not mark another entry of the explorer while the user works there, and commands still act on the marked one.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task QuietPageKeepsTheMarkedEntry() => Interface.RunAsync(static async view =>
    {
        var shell = view.Shell;
        var (west, east) = await OpenBothAsync(view);
        var stays = shell.Pages.Open(Third, () => new FakePage(Third, east) { Item = new(CatalogKind.Table, "customers", Schema) });
        _ = shell.Pages.Open(First, () => new FakePage(First, west));
        shell.Explorer.Select(east, new(CatalogKind.Table, Orders, Schema));
        _ = shell.Explorer.FocusList();
        await Assert.That(shell.Explorer.Selected!.Name).IsEqualTo(Orders);
        await Assert.That(await shell.Sources.CloseAsync(west)).IsTrue();
        await Assert.That(shell.Pages.Current).IsSameReferenceAs(stays);
        await Assert.That(shell.Explorer.Selected!.Name).IsEqualTo(Orders);
        await Assert.That(FocusFinder.IsWithin(shell.Explorer.List)).IsTrue();
        await Assert.That(shell.UsesExplorer).IsTrue();
        await Assert.That(shell.Target.Item!.Name).IsEqualTo(Orders);
    });

    /// <summary>The explorer of a narrow window stays open while the user types in it, although a page becomes active by itself. A page that the user opens still closes it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task QuietPageKeepsTheNarrowExplorer() => Interface.RunAsync(static async view =>
    {
        Interface.Resize(view, NarrowWidth, NarrowHeight);
        var shell = view.Shell;
        var (west, east) = await OpenBothAsync(view);
        _ = shell.Pages.Open(Third, () => new FakePage(Third, east));
        _ = shell.Pages.Open(First, () => new FakePage(First, west));
        await Assert.That(shell.Explorer.IsEffectivelyVisible).IsFalse();
        shell.ShowExplorer!();
        shell.Explorer.FocusSearch();
        Interface.Type(view, "or");
        await Assert.That(await shell.Sources.CloseAsync(west)).IsTrue();
        await Assert.That(shell.Explorer.IsEffectivelyVisible).IsTrue();
        Interface.Type(view, "d");
        await Assert.That((Interface.Focused(view) as TextBox)?.Text).IsEqualTo("ord");
        var other = shell.Pages.Open(Second, static () => new FakePage(Second));
        await Assert.That(shell.Explorer.IsEffectivelyVisible).IsFalse();
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(other.View);
    });

    /// <summary>Closing a source keeps the text in the search box and the matches in other sources, and the keyboard moves from its match to the next one.</summary>
    /// <param name="inList">Whether the keyboard is on the match of the source that closes, instead of in the search box.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ClosedSourceKeepsTheSearch(bool inList) => Interface.RunAsync(async view =>
    {
        var shell = view.Shell;
        shell.Search = null;
        var (west, east) = await OpenBothAsync(view);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = shell.Pages.Open(First, () => new FakePage(First, west) { Closing = gate });
        var closing = shell.Sources.CloseAsync(west);
        Interface.Press(view, PhysicalKey.P, RawInputModifiers.Control);
        Interface.Type(view, "ord");
        await Interface.UntilAsync(() => shell.Explorer is { IsSearching: true, Found.Count: 1 + 1 });
        if (inList)
        {
            Interface.Press(view, PhysicalKey.ArrowDown);
            await Assert.That(shell.Explorer.Selected!.Session).IsSameReferenceAs(west);
        }

        gate.SetResult();
        await Assert.That(await closing).IsTrue();
        await Assert.That(shell.Explorer.IsSearching).IsTrue();
        await Assert.That(shell.Explorer.Found.Count).IsEqualTo(1);
        await Assert.That(shell.Explorer.Found[0].Session).IsSameReferenceAs(east);
        await Assert.That(Interface.Find<TextBlock>(shell.Explorer, static block => block.Text is "1 match").IsEffectivelyVisible).IsTrue();
        if (inList)
        {
            await Assert.That(FocusFinder.IsWithin(shell.Explorer.List)).IsTrue();
            await Assert.That(shell.Explorer.Selected!.Session).IsSameReferenceAs(east);
        }
        else
        {
            await Assert.That((Interface.Focused(view) as TextBox)?.Text).IsEqualTo("ord");
        }
    });

    /// <summary>When the source with the keyboard closes, the next source has it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ClosedSourcePassesTheKeyboardOn() => Interface.RunAsync(static async view =>
    {
        var shell = view.Shell;
        var (west, east) = await OpenBothAsync(view);
        shell.Explorer.Select(west, new(CatalogKind.Table, Orders, Schema));
        _ = shell.Explorer.FocusList();
        await Assert.That(shell.Explorer.Selected!.Session).IsSameReferenceAs(west);
        await Assert.That(await shell.Sources.CloseAsync(west)).IsTrue();
        await Assert.That(FocusFinder.IsWithin(shell.Explorer.List)).IsTrue();
        await Assert.That(shell.Explorer.Selected).IsSameReferenceAs(shell.Explorer.Nodes[0]);
        await Assert.That(shell.Explorer.Nodes[0].Session).IsSameReferenceAs(east);
    });

    /// <summary>Opens two sources with the same tables.</summary>
    /// <param name="view">Main view.</param>
    /// <returns>The source that closes, and the one that stays open.</returns>
    private static async Task<(FakeSession West, FakeSession East)> OpenBothAsync(MainView view)
    {
        var (west, east) = (new FakeSession(West, Browse), new FakeSession(East, Browse));
        await view.Shell.Sources.AddAsync(west, null);
        await view.Shell.Sources.AddAsync(east, null);
        return (west, east);
    }

    /// <summary>Lists two tables in the usual schema.</summary>
    /// <param name="parent">Entry, or null for the source.</param>
    /// <returns>Entries.</returns>
    private static IReadOnlyList<CatalogItem> Browse(CatalogItem? parent) => parent switch
    {
        null => [new(CatalogKind.Schema, Schema)],
        { Kind: CatalogKind.Schema } => [new(CatalogKind.Table, "customers", Schema), new(CatalogKind.Table, Orders, Schema)],
        _ => [],
    };
}
