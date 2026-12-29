// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Shell;

/// <summary>Checks that pages which open late leave the user in the page where the user is, and that all others come to the front.</summary>
public sealed class LatePageTests
{
    /// <summary>Page in which the user works.</summary>
    private const string Own = "own";

    /// <summary>Page that a command opens.</summary>
    private const string Other = "other";

    /// <summary>Table that has another name afterwards.</summary>
    private const string Renamed = "renamed";

    /// <summary>First section of a page.</summary>
    private const string First = "first";

    /// <summary>Second section of a page.</summary>
    private const string Second = "second";

    /// <summary>Table of a page.</summary>
    private static readonly CatalogItem Table = new(CatalogKind.Table, "t", "main");

    /// <summary>A page that opens while the user types gets a tab, and a page that is open already stays behind. The status bar tells it, and a click shows the page.</summary>
    /// <param name="isOpen">Whether the page was open before.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LatePageLeavesTyping(bool isOpen) => Interface.RunAsync(async view =>
    {
        var pages = view.Shell.Pages;
        if (isOpen)
        {
            _ = pages.Open(Other, static () => new FakePage(Other));
        }

        var own = await OpenAsync(view, Own);
        var held = HeldCommand.Press(view, () => OpenOther(view));
        held.ReleaseAfter("SEL");
        await held.Completion;
        Interface.Type(view, "ECT");
        await Assert.That(((TextBox)own.View).Text).IsEqualTo("SELECT");
        await Assert.That(pages.Current).IsSameReferenceAs(own);
        await Assert.That(pages.Items.Count).IsEqualTo(1 + 1);
        await Assert.That(view.Shell.Work.Latest.Value.Text).IsEqualTo("other is open.");
        await Interface.ClickWhenReadyAsync(Tab(view, Other));
        await Assert.That(pages.Current!.Key).IsEqualTo(Other);
        await Assert.That(pages.Current.View.IsEffectivelyVisible).IsTrue();
    });

    /// <summary>A page that the user waits for comes to the front with the keyboard, also when it was open before, and so does one after an answered question.</summary>
    /// <param name="isOpen">Whether the page was open before.</param>
    /// <param name="asks">Whether the command asks something first.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MatrixDataSource]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ExpectedPageComesToTheFront([Matrix(false, true)] bool isOpen, [Matrix(false, true)] bool asks) => Interface.RunAsync(async view =>
    {
        var pages = view.Shell.Pages;
        if (isOpen)
        {
            _ = pages.Open(Other, static () => new FakePage(Other));
        }

        _ = await OpenAsync(view, Own);
        var held = HeldCommand.Press(view, async () =>
        {
            if (!asks || await view.Shell.Dialogs.ConfirmAsync("Open it?", "It is large.", "Open"))
            {
                await OpenOther(view);
            }
        });
        held.Release();
        if (asks)
        {
            await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
            Interface.Press(view, PhysicalKey.Enter);
        }

        await held.Completion;
        await Assert.That(pages.Current!.Key).IsEqualTo(Other);
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(pages.Current.View);
    });

    /// <summary>The start page stays while the user works in it. The tab of the new page shows the page, with the mouse or the keyboard.</summary>
    /// <param name="isRestored">Whether a stored editor returns instead of a page that a command opens.</param>
    /// <param name="clicks">Whether the user clicks the tab.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MatrixDataSource]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task StartPageStaysWhileItIsUsed([Matrix(false, true)] bool isRestored, [Matrix(false, true)] bool clicks) => Interface.RunAsync(async view =>
    {
        var pages = view.Shell.Pages;
        var held = HeldCommand.Press(view, () =>
        {
            _ = pages.Open(Other, static () => new FakePage(Other), activates: !isRestored);
            return Task.CompletedTask;
        });
        var button = Interface.Find<Button>(pages.Start, static button => button.IsEffectivelyVisible);
        Interface.Focus(button);
        Interface.Press(view, PhysicalKey.Tab);
        var focused = Interface.Focused(view);
        await Assert.That(focused).IsNotNull();
        held.Release();
        await held.Completion;
        await Assert.That(pages.Current).IsNull();
        await Assert.That(pages.Start.IsEffectivelyVisible).IsTrue();
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(focused);
        var tab = Tab(view, Other);
        await Assert.That(tab.IsEffectivelyVisible).IsTrue();
        await Assert.That(tab.IsSelected).IsFalse();
        if (clicks)
        {
            await Interface.ClickWhenReadyAsync(tab);
        }
        else
        {
            Interface.Press(view, PhysicalKey.Tab, RawInputModifiers.Control);
        }

        await Assert.That(pages.Current?.Key).IsEqualTo(Other);
        await Assert.That(pages.Start.IsEffectivelyVisible).IsFalse();
        await Assert.That(await pages.CloseAsync(pages.Items)).IsTrue();
        await Assert.That(pages.Start.IsEffectivelyVisible).IsTrue();
        await Assert.That(Interface.Find<TabStrip>(pages).IsEffectivelyVisible).IsFalse();
    });

    /// <summary>A click on the active tab with Ctrl leaves the tab marked.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ActiveTabStaysMarked() => Interface.RunAsync(static async view =>
    {
        _ = await OpenAsync(view, Other);
        _ = await OpenAsync(view, Own);
        var tab = Tab(view, Own);
        var window = TopLevel.GetTopLevel(view)!;
        var point = tab.TranslatePoint(new Rect(tab.Bounds.Size).Center, window)!.Value;
        window.MouseDown(point, MouseButton.Left, RawInputModifiers.Control);
        window.MouseUp(point, MouseButton.Left, RawInputModifiers.Control);
        await Assert.That(tab.IsSelected).IsTrue();
        await Assert.That(view.Shell.Pages.Current!.Key).IsEqualTo(Own);
    });

    /// <summary>A page that is closed and opened again under another name keeps its place in front of the user, unless the user has started to work in the page that was visible meanwhile.</summary>
    /// <param name="continues">Whether the user types while the page is missing.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ReplacedPageReturns(bool continues) => Interface.RunAsync(async view =>
    {
        var pages = view.Shell.Pages;
        _ = await OpenAsync(view, Other);
        var own = await OpenAsync(view, Own);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var held = HeldCommand.Press(view, async () =>
        {
            _ = await pages.CloseAsync(own);
            await gate.Task;
            _ = pages.Open(Renamed, static () => new FakePage(Renamed));
        });
        held.ReleaseAfter("SEL");
        await Interface.UntilAsync(() => pages.Current?.Key == Other);
        if (continues)
        {
            Interface.Type(view, "ECT");
        }

        gate.SetResult();
        await held.Completion;
        await Assert.That(pages.Current!.Key).IsEqualTo(continues ? Other : Renamed);
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(pages.Current.View);
    });

    /// <summary>A command that asks for another section late leaves the user in the visible one, and one that is not late shows it.</summary>
    /// <param name="continues">Whether the user types while the command waits.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LateSectionLeavesTyping(bool continues) => Interface.RunAsync(async view =>
    {
        var created = new Dictionary<string, FakeSection>();
        var sections = view.Shell.TableSections;
        sections.Clear();
        sections.Add(new(First, First, 1, static _ => true, context => created[First] = new(context)));
        sections.Add(new(Second, Second, 1 + 1, static _ => true, context => created[Second] = new(context)));
        var page = view.Shell.OpenTable(new FakeSession("source"), Table, First)!;
        await Interface.UntilAsync(() => FocusFinder.IsWithin(created[First].View));
        var held = HeldCommand.Press(view, () =>
        {
            page.Go(Second);
            return Task.CompletedTask;
        });
        if (continues)
        {
            Interface.Type(view, "SEL");
        }

        held.Release();
        await held.Completion;
        await Assert.That(page.CurrentId).IsEqualTo(continues ? First : Second);
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(created[page.CurrentId!].View);
    });

    /// <summary>A page with unsaved work that is asked late does not come to the front.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LateQuestionLeavesTheVisiblePage() => Interface.RunAsync(static async view =>
    {
        var pages = view.Shell.Pages;
        var changed = await OpenAsync(view, Other);
        changed.Title.Value = changed.Title.Value with { IsChanged = true };
        changed.Allows = false;
        var own = await OpenAsync(view, Own);
        var held = HeldCommand.Press(view, () => pages.CloseAsync(changed));
        held.ReleaseAfter("SEL");
        await held.Completion;
        await Assert.That(changed.Questions).IsEqualTo(1);
        await Assert.That(pages.Current).IsSameReferenceAs(own);
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(own.View);
    });

    /// <summary>Work that nobody asked for shows its page only when nothing else is open and nobody uses the window.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PageOfNobodyFillsAnEmptyWindow() => Interface.RunAsync(static async view =>
    {
        var (shell, pages) = (view.Shell, view.Shell.Pages);
        Interface.ClearFocus(view);
        await CheckAsync(Other);
        await Assert.That(pages.Current?.Key).IsEqualTo(Other);
        pages.Activate(pages.Current!);
        await CheckAsync(Own);
        await Assert.That(pages.Current?.Key).IsEqualTo(Other);

        async Task CheckAsync(string name)
        {
            shell.Steps.BeginAlone();
            await Task.Yield();
            _ = pages.Open(name, () => new FakePage(name));
        }
    });

    /// <summary>Of several files that open one after another, only those before the next key take the keyboard.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LaterFileLeavesTyping() => Interface.RunAsync(static async view =>
    {
        var shell = view.Shell;
        var own = await OpenAsync(view, Own);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        shell.Sources.Openers.Insert(0, async path =>
        {
            if (path.EndsWith("slow", StringComparison.Ordinal))
            {
                await gate.Task;
                return true;
            }

            _ = await shell.Sources.OpenAsync("Opening", static _ => Task.FromResult<IDataSession>(new FakeSession("fast", static parent => parent is null ? [Table] : [])), null);
            return true;
        });
        var opening = shell.Sources.OpenPathsAsync(["slow", "fast"]);
        Interface.Type(view, "SEL");
        gate.SetResult();
        await opening;
        Interface.Type(view, "ECT");
        await Assert.That(((TextBox)own.View).Text).IsEqualTo("SELECT");
        await Assert.That(shell.Pages.Current).IsSameReferenceAs(own);
        await Assert.That(shell.Sources.Items.Count).IsEqualTo(1);
    });

    /// <summary>A slow file comes to the front although the user has typed something, when the user has asked for the same file again.</summary>
    /// <param name="again">Whether the user asks again.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FileThatIsAskedForAgainComesToTheFront(bool again) => Interface.RunAsync(async view =>
    {
        var sources = view.Shell.Sources;
        var own = await OpenAsync(view, Own);
        var (reached, gate) = (new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously), new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
        sources.Openers.Insert(0, async _ =>
        {
            reached.SetResult();
            await gate.Task;
            await OpenOther(view);
            return true;
        });
        var first = sources.OpenPathsAsync(["slow"]);

        // Both requests find out the complete path on other threads. The second one must not get ahead, because this check waits for it.
        await reached.Task;
        Interface.Type(view, "SEL");
        await (again ? sources.OpenPathsAsync(["slow"]) : Task.CompletedTask);
        gate.SetResult();
        await first;
        await Assert.That(view.Shell.Pages.Items.Count).IsEqualTo(1 + 1);
        await Assert.That(view.Shell.Pages.Current!.Key).IsEqualTo(again ? Other : Own);
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(again ? view.Shell.Pages.Current.View : own.View);
    });

    /// <summary>A source that is open already is selected for someone who waits for it, and not for someone who has gone on.</summary>
    /// <param name="goesOn">Whether the user goes on.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OpenSourceIsSelectedOnce(bool goesOn) => Interface.RunAsync(async view =>
    {
        var shell = view.Shell;
        var (first, second) = (new FakeSession(First), new FakeSession(Second));
        await shell.Sources.AddAsync(first, null);
        await shell.Sources.AddAsync(second, null);
        shell.Explorer.Select(second, null);
        var held = HeldCommand.Press(view, () =>
        {
            shell.Sources.ShowOpen(first);
            return Task.CompletedTask;
        });
        if (goesOn)
        {
            Interface.Press(view, PhysicalKey.F8);
        }

        held.Release();
        await held.Completion;
        await Assert.That(shell.Explorer.Selected?.Session).IsSameReferenceAs(goesOn ? second : first);
        await Assert.That(shell.Work.Latest.Value.Text).IsEqualTo($"{First} is already open.");
    });

    /// <summary>Opens a page whose text field has the keyboard.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="name">Name.</param>
    /// <returns>The page.</returns>
    private static async Task<FakePage> OpenAsync(MainView view, string name)
    {
        var page = view.Shell.Pages.Open(name, () => new FakePage(name));
        await Interface.UntilAsync(() => FocusFinder.IsWithin(page.View));
        return page;
    }

    /// <summary>Opens the other page or shows it again.</summary>
    /// <param name="view">Main view.</param>
    /// <returns>Completion.</returns>
    private static Task OpenOther(MainView view)
    {
        _ = view.Shell.Pages.Open(Other, static () => new FakePage(Other));
        return Task.CompletedTask;
    }

    /// <summary>Finds a tab.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="name">Page.</param>
    /// <returns>The tab.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static PageTab Tab(MainView view, string name) => Interface.Find<PageTab>(view, tab => tab.Page.Key == name);
}
