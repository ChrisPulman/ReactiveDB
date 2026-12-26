// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Shell;

/// <summary>Checks open pages and their tabs with real keys and clicks.</summary>
public sealed class WorkspaceTests
{
    /// <summary>First page.</summary>
    private const string First = "first";

    /// <summary>Second page.</summary>
    private const string Second = "second";

    /// <summary>Third page.</summary>
    private const string Third = "third";

    /// <summary>Pages that do not fit beside each other.</summary>
    private const int ManyPages = 40;

    /// <summary>A key opens one page, and opening it again activates it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SameKeyActivates() => Interface.RunAsync(static async view =>
    {
        var pages = view.Shell.Pages;
        var first = pages.Open(First, static () => new FakePage(First));
        _ = pages.Open(Second, static () => new FakePage(Second));
        await Assert.That(pages.Current!.Key).IsEqualTo(Second);
        var again = pages.Open(First, static () => new FakePage(First));
        await Assert.That(again).IsSameReferenceAs(first);
        await Assert.That(pages.Current).IsSameReferenceAs(first);
        await Assert.That(Names(pages)).IsEqualTo("first second");
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(first.View);
    });

    /// <summary>Shortcuts step through the pages, move them and close them.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ShortcutsStepMoveAndClose() => Interface.RunAsync(static async view =>
    {
        var pages = Open(view);
        Interface.Press(view, PhysicalKey.Tab, RawInputModifiers.Control);
        await Assert.That(pages.Current!.Key).IsEqualTo(First);
        Interface.Press(view, PhysicalKey.Tab, RawInputModifiers.Control | RawInputModifiers.Shift);
        await Assert.That(pages.Current!.Key).IsEqualTo(Third);
        Interface.Press(view, PhysicalKey.PageUp, RawInputModifiers.Control);
        await Assert.That(pages.Current!.Key).IsEqualTo(Second);
        Interface.Press(view, PhysicalKey.PageDown, RawInputModifiers.Control);
        await Assert.That(pages.Current!.Key).IsEqualTo(Third);
        Interface.Press(view, PhysicalKey.PageUp, RawInputModifiers.Control | RawInputModifiers.Shift);
        await Assert.That(Names(pages)).IsEqualTo("first third second");
        Interface.Press(view, PhysicalKey.W, RawInputModifiers.Control);
        await Assert.That(Names(pages)).IsEqualTo("first second");
        await Assert.That(pages.Current!.Key).IsEqualTo(Second);
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(pages.Current.View);
    });

    /// <summary>A middle click and the Close button close a tab, and the start page returns at the end.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PointerClosesTabs() => Interface.RunAsync(static async view =>
    {
        var pages = Open(view);
        Interface.Click(Tab(view, First), MouseButton.Middle);
        await Assert.That(Names(pages)).IsEqualTo("second third");
        Interface.Click(Interface.Find<Button>(Tab(view, Second)));
        await Assert.That(Names(pages)).IsEqualTo(Third);
        Interface.Click(Interface.Find<Button>(Tab(view, Third)));
        await Assert.That(pages.Items).IsEmpty();
        await Assert.That(pages.Start.IsEffectivelyVisible).IsTrue();
    });

    /// <summary>A click does not close the tab that has just come under the pointer, because a page before it has closed by itself, and a later click does.</summary>
    /// <param name="button">Mouse button: the left one on the Close button, or the middle one on the tab.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(MouseButton.Left)]
    [Arguments(MouseButton.Middle)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EarlyClickClosesNoOtherTab(MouseButton button) => Interface.RunAsync(async view =>
    {
        var pages = Open(view);
        var strip = Interface.Find<PageStrip>(view);
        strip.ReactionTime = TimeSpan.FromHours(1);
        await Assert.That(await pages.CloseAsync(pages.Items[0])).IsTrue();
        Click();
        await Assert.That(Names(pages)).IsEqualTo("second third");
        strip.ReactionTime = TimeSpan.Zero;
        Click();
        await Assert.That(Names(pages)).IsEqualTo(Third);

        void Click() => Interface.Click(button is MouseButton.Left ? Interface.Find<Button>(Tab(view, Second)) : Tab(view, Second), button);
    });

    /// <summary>A page that asks about unsaved work can stay open.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task UnsavedPageStaysOpen() => Interface.RunAsync(static async view =>
    {
        var pages = Open(view);
        var second = (FakePage)pages.Items[1];
        second.Allows = false;
        second.Title.Value = second.Title.Value with { IsChanged = true };
        await Assert.That(await pages.CloseAsync(pages.Items)).IsFalse();
        await Assert.That(second.Questions).IsEqualTo(1);
        await Assert.That(pages.Items).Contains(second);
        await Assert.That(pages.Current).IsSameReferenceAs(second);
        second.Allows = true;
        await Assert.That(await pages.CloseAsync(pages.Items)).IsTrue();
        await Assert.That(second.IsDisposed).IsTrue();
    });

    /// <summary>Closing a source closes its pages, unless a page refuses.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PagesCloseWithTheirSource() => Interface.RunAsync(static async view =>
    {
        var shell = view.Shell;
        var session = new FakeSession("warehouse");
        await shell.Sources.AddAsync(session, null);
        var own = shell.Pages.Open(First, () => new FakePage(First, session));
        var other = shell.Pages.Open(Second, static () => new FakePage(Second));
        own.Allows = false;
        await Assert.That(await shell.Sources.CloseAsync(session)).IsFalse();
        await Assert.That(session.IsDisposed).IsFalse();
        own.Allows = true;
        await Assert.That(await shell.Sources.CloseAsync(session)).IsTrue();
        await Assert.That(own.IsDisposed).IsTrue();
        await Assert.That(session.IsDisposed).IsTrue();
        await Assert.That(other.IsDisposed).IsFalse();
    });

    /// <summary>Activating a page selects its source without taking the keyboard from the page.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ActivationSelectsSource() => Interface.RunAsync(static async view =>
    {
        var shell = view.Shell;
        var (left, right) = (new FakeSession("west"), new FakeSession("east"));
        await shell.Sources.AddAsync(left, null);
        await shell.Sources.AddAsync(right, null);
        _ = shell.Pages.Open(First, () => new FakePage(First, left));
        _ = shell.Pages.Open(Second, () => new FakePage(Second, right));
        await Assert.That(shell.Explorer.Selected!.Session).IsSameReferenceAs(right);
        Interface.Press(view, PhysicalKey.Tab, RawInputModifiers.Control);
        await Assert.That(shell.Explorer.Selected!.Session).IsSameReferenceAs(left);
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(shell.Pages.Current!.View);
    });

    /// <summary>Tabs stay on one line, a button lists all of them, and the active tab scrolls into view.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ManyTabsStayOnOneLine() => Interface.RunAsync(static async view =>
    {
        var pages = view.Shell.Pages;
        for (var index = 0; index < ManyPages; index++)
        {
            var name = $"page number {index}";
            _ = pages.Open(name, () => new FakePage(name));
        }

        Dispatcher.UIThread.RunJobs();
        var strip = Interface.Find<TabStrip>(view);
        var last = Tab(view, $"page number {ManyPages - 1}");
        await Assert.That(strip.Bounds.Height).IsLessThan(last.Bounds.Height + 1);
        var right = last.TranslatePoint(new(last.Bounds.Width, 0), view)!.Value.X;
        await Assert.That(right).IsLessThanOrEqualTo(view.Bounds.Width + 1);
        var all = Interface.Find<Button>(view, static button => ToolTip.GetTip(button) as string == "All open pages");
        await Assert.That(all.IsEffectivelyVisible).IsTrue();
        pages.Activate(pages.Items[0]);
        Dispatcher.UIThread.RunJobs();
        var first = Tab(view, "page number 0").TranslatePoint(default, strip.Parent as Control ?? strip)!.Value.X;
        await Assert.That(first).IsGreaterThanOrEqualTo(-1);
    });

    /// <summary>Dragging a tab changes the order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DraggingReorders() => Interface.RunAsync(static async view =>
    {
        var pages = Open(view);
        var window = TopLevel.GetTopLevel(view)!;
        var (from, middle, to) = (Center(First), Center(Second), Center(Third));
        window.MouseDown(from, MouseButton.Left);
        window.MouseMove(middle.WithX(middle.X + 1));
        window.MouseMove(to.WithX(to.X + 1));
        window.MouseUp(to, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        await Assert.That(Names(pages)).IsEqualTo("second third first");

        Point Center(string name)
        {
            var tab = Tab(view, name);
            return tab.TranslatePoint(new Rect(tab.Bounds.Size).Center, window)!.Value;
        }
    });

    /// <summary>The menu of a tab applies to that tab, not to the active one.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TabMenuUsesItsTab() => Interface.RunAsync(static async view =>
    {
        var pages = Open(view);
        var shell = view.Shell;
        var target = new CommandTarget(shell, null, null, pages.Items[0]);
        var menu = shell.Commands.Menu(CommandPlaces.PageMenu, target);
        await Assert.That(menu.Exists(static item => item is MenuItem { Header: "Close page first" })).IsTrue();
        await shell.Commands.RunAsync("close-others", target);
        await Assert.That(Names(pages)).IsEqualTo(First);
        await shell.Commands.RunAsync("copy-page-name", target);
        await Assert.That(shell.Work.Latest.Value.Text).IsEqualTo("Copied first");
    });

    /// <summary>Opens three pages.</summary>
    /// <param name="view">Main view.</param>
    /// <returns>The workspace.</returns>
    private static Workspace Open(MainView view)
    {
        foreach (var name in (string[])[First, Second, Third])
        {
            _ = view.Shell.Pages.Open(name, () => new FakePage(name));
        }

        return view.Shell.Pages;
    }

    /// <summary>Joins the page names in their order.</summary>
    /// <param name="pages">Workspace.</param>
    /// <returns>Names.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Names(Workspace pages)
    {
        var names = new List<string>();
        foreach (var page in pages.Items)
        {
            names.Add(page.Key);
        }

        return string.Join(' ', names);
    }

    /// <summary>Finds a tab.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="name">Page.</param>
    /// <returns>The tab.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static PageTab Tab(MainView view, string name) => Interface.Find<PageTab>(view, tab => tab.Page.Key == name);
}
