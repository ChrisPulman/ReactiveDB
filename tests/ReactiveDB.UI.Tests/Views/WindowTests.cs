// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Threading;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Features.Queries;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Tests.Shell;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Checks the window, its remembered layout and drag and drop.</summary>
public sealed class WindowTests
{
    /// <summary>Changed window width.</summary>
    private const double Width = 1000;

    /// <summary>Changed window height.</summary>
    private const double Height = 640;

    /// <summary>Remembered explorer width.</summary>
    private const double ExplorerWidth = 333;

    /// <summary>Remembered share of the editor.</summary>
    private const double EditorShare = 0.7;

    /// <summary>Width of a window whose explorer covers the pages.</summary>
    private const double NarrowWidth = 700;

    /// <summary>Text size of editors.</summary>
    private const double TextSize = 20;

    /// <summary>Closing the window stores its size and the hidden explorer, and closes the sources.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ClosingStoresLayout() => Interface.RunAsync(static async (application, view) =>
    {
        var session = new FakeSession("shop");
        await view.Shell.Sources.AddAsync(session, null);
        Interface.Resize(view, Width, Height);
        Interface.Press(view, PhysicalKey.B, RawInputModifiers.Control);
        ((Window)TopLevel.GetTopLevel(view)!).Close();
        await Interface.UntilAsync(() => session.IsDisposed);
        var layout = application.Settings!.State.Value.Window;
        await Assert.That(layout.Width).IsEqualTo(Width);
        await Assert.That(layout.Height).IsEqualTo(Height);
        await Assert.That(layout.HidesExplorer).IsTrue();
    });

    /// <summary>A window opens with the remembered size, explorer, splitter and text size.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LayoutReturns() => Interface.RunAsync(
        static settings => settings with
        {
            EditorTextSize = TextSize,
            Layout = new WindowLayout(Width, Height, false, ExplorerWidth).WithSplit("query", EditorShare),
        },
        static async (_, view) =>
        {
            await Assert.That(view.Bounds.Size).IsEqualTo(new(Width, Height));
            await Assert.That(view.Shell.Explorer.Bounds.Width).IsEqualTo(ExplorerWidth);
            var page = await OpenAsync(view);
            var editor = page.Query.Editor;
            await Assert.That(editor.TextSize).IsEqualTo(TextSize);
            await Assert.That(editor.Bounds.Height / page.View.Bounds.Height).IsGreaterThan(EditorShare - (1 - EditorShare));
        });

    /// <summary>A source that is read slowly does not take the keyboard from a page that was opened meanwhile.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SlowSourceLeavesKeyboard() => Interface.RunAsync(static async view =>
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var added = view.Shell.Sources.AddAsync(new FakeSession("shop") { Gate = gate }, null);
        var page = view.Shell.Pages.Open("page", static () => new FakePage("page"));
        await Interface.UntilAsync(() => FocusFinder.IsWithin(page.View));
        gate.SetResult();
        await added;
        await Assert.That(FocusFinder.IsWithin(page.View)).IsTrue();
        await view.Shell.Sources.AddAsync(new FakeSession("store"), null);
        await Assert.That(FocusFinder.IsWithin(view.Shell.Explorer)).IsTrue();
    });

    /// <summary>A source that was opened while the user types in a page opens its editors beside the page, and leaves the keyboard there.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OpenedSourceLeavesTypingAlone()
    {
        const string sql = "SELECT 9";
        using var directory = new TemporaryDirectory();
        var path = directory.File("shop.dbrx");

        // A source with one table shows it, and stored editors return.
        var session = await SourceFactory.OpenDatabaseAsync(path, true, CancellationToken.None);
        _ = await session.ExecuteAsync("CREATE TABLE orders (id INTEGER)", CancellationToken.None);
        await Interface.RunAsync(settings => settings with { Editors = [new(path, "Query 9", sql)] }, async (_, view) =>
        {
            var shell = view.Shell;
            var page = shell.Pages.Open("page", static () => new FakePage("page"));
            await Interface.UntilAsync(() => FocusFinder.IsWithin(page.View));
            var gate = new TaskCompletionSource<IDataSession>(TaskCreationOptions.RunContinuationsAsynchronously);
            var opening = shell.Sources.OpenAsync("Opening shop", _ => gate.Task, null);
            Interface.Type(view, "SEL");
            gate.SetResult(session);
            await Assert.That(await opening).IsNotNull();
            Interface.Type(view, "ECT");
            await Assert.That(((TextBox)page.View).Text).IsEqualTo("SELECT");
            await Assert.That(shell.Pages.Current).IsSameReferenceAs(page);
            await Assert.That(shell.Pages.Items is [_, QueryPage { Sql: sql }]).IsTrue();
            await Assert.That(shell.Work.Latest.Value.Text).IsEqualTo($"{session.Name} is open.");
        });
    }

    /// <summary>A button that is held down while a source opens still works when it is released, because the keyboard stays with it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OpenedSourceKeepsAPress() => Interface.RunAsync(static async view =>
    {
        var clicks = 0;
        var button = new Button { Content = "Work" };
        button.Click += (_, _) => clicks++;
        var shell = view.Shell;
        _ = shell.Pages.Open("page", () => new FakePage("page") { Content = button });
        await Interface.UntilAsync(() => button.IsEffectivelyVisible);
        var gate = new TaskCompletionSource<IDataSession>(TaskCreationOptions.RunContinuationsAsynchronously);
        var opening = shell.Sources.OpenAsync("Opening shop", _ => gate.Task, null);
        var window = TopLevel.GetTopLevel(view)!;
        var point = button.TranslatePoint(new Rect(button.Bounds.Size).Center, window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        gate.SetResult(new FakeSession("shop"));
        await Assert.That(await opening).IsNotNull();
        window.MouseUp(point, MouseButton.Left);
        await Assert.That(clicks).IsEqualTo(1);
    });

    /// <summary>A name dropped on the editor is inserted where the caret shows it before.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DroppedNameIsInserted() => Interface.RunAsync(static async view =>
    {
        var page = await OpenAsync(view);
        page.Query.Sql = "SELECT * FROM ";
        var editor = page.Query.Editor;
        Dispatcher.UIThread.RunJobs();
        var window = TopLevel.GetTopLevel(view)!;
        var point = editor.TranslatePoint(new Rect(editor.Bounds.Size).Center, window)!.Value;
        using var data = new DataTransfer();
        data.Add(DataTransferItem.CreateText("customers"));
        window.DragDrop(point, RawDragEventType.DragEnter, data, DragDropEffects.Copy);
        window.DragDrop(point, RawDragEventType.DragOver, data, DragDropEffects.Copy);
        await Assert.That(editor.IsFocused).IsTrue();
        await Assert.That(editor.Buffer.Caret).IsEqualTo(editor.Buffer.Text.End);
        window.DragDrop(point, RawDragEventType.Drop, data, DragDropEffects.Copy);
        await Assert.That(page.Sql).IsEqualTo("SELECT * FROM customers");
    });

    /// <summary>In a narrow window the explorer covers the page, closes with Escape and returns the keyboard.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task NarrowExplorerCloses() => Interface.RunAsync(static async view =>
    {
        Interface.Resize(view, NarrowWidth, Height);
        var page = await OpenAsync(view);
        var explorer = view.Shell.Explorer;
        await Assert.That(explorer.IsEffectivelyVisible).IsFalse();
        Interface.Press(view, PhysicalKey.B, RawInputModifiers.Control);
        await Assert.That(explorer.IsEffectivelyVisible).IsTrue();
        await Assert.That(FocusFinder.IsWithin(explorer)).IsTrue();
        Interface.Press(view, PhysicalKey.Escape);
        await Assert.That(explorer.IsEffectivelyVisible).IsFalse();
        await Assert.That(FocusFinder.IsWithin(page.View)).IsTrue();
        Interface.Resize(view, Width, Height);
        await Assert.That(explorer.IsEffectivelyVisible).IsTrue();
    });

    /// <summary>A tab becomes wide enough for a new name.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RenamedTabShowsItsName() => Interface.RunAsync(static async view =>
    {
        const string name = "Cheap products";
        var page = await OpenAsync(view);
        page.Query.Sql = "SELECT 1";
        Dispatcher.UIThread.RunJobs();
        var saved = view.Shell.Commands.RunAsync("save-query");
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        Interface.Find<TextBox>(view.Shell.Dialogs, static box => box.IsFocused).Text = name;
        Interface.Click(view.Shell.Dialogs, "Save query");
        await saved;
        Dispatcher.UIThread.RunJobs();
        var label = Interface.Find<TextBlock>(Interface.Find<PageTab>(view, static _ => true), static text => text.Text == name);
        await Assert.That(label.TextLayout.TextLines[0].HasCollapsed).IsFalse();
    });

    /// <summary>Preferences changed in the dialog apply at once.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PreferencesApply() => Interface.RunAsync(static async (application, view) =>
    {
        var page = await OpenAsync(view);
        var closed = view.Shell.Commands.RunAsync(CommandIds.Settings);
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        var size = Interface.Find<TextBox>(view.Shell.Dialogs, static box => Avalonia.Automation.AutomationProperties.GetName(box) == "Text size of editors");
        size.Text = "20";
        Interface.Click(Interface.Find<CheckBox>(view.Shell.Dialogs, static box => Avalonia.Automation.AutomationProperties.GetName(box)?.StartsWith("Ask before", StringComparison.Ordinal) is true));
        Interface.Click(view.Shell.Dialogs, "Save");
        await closed;
        await Assert.That(application.Settings!.State.Value.ConfirmDestructive).IsFalse();
        await Assert.That(page.Query.Editor.TextSize).IsEqualTo(TextSize);
    });

    /// <summary>Opens an empty database with an editor.</summary>
    /// <param name="view">Main view.</param>
    /// <returns>The page.</returns>
    private static async Task<QueryPage> OpenAsync(MainView view)
    {
        await view.Shell.Commands.RunAsync("new-memory");
        await view.Shell.Commands.RunAsync(CommandIds.NewQuery);
        await Interface.UntilAsync(() => view.Shell.Pages.Current is QueryPage);
        return (QueryPage)view.Shell.Pages.Current!;
    }
}
