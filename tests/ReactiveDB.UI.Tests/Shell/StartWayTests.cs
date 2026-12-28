// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Features.Sources;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Shell;

/// <summary>Checks that dialogs and pages take the keyboard after every way to start something, however long it takes.</summary>
public sealed class StartWayTests
{
    /// <summary>Text that the user types.</summary>
    private const string Sales = "sales";

    /// <summary>Table in the explorer.</summary>
    private const string Orders = "orders";

    /// <summary>Button of the toolbar.</summary>
    private const string ToolButton = "Connect…";

    /// <summary>Largest number of keys that lead to a menu entry.</summary>
    private const int MostKeys = 60;

    /// <summary>Starts the command in each way.</summary>
    private static readonly Dictionary<StartWay, Func<MainView, Task>> Ways = new()
    {
        [StartWay.Shortcut] = UseShortcut,
        [StartWay.MenuClick] = static view => UseMenu(view, false),
        [StartWay.MenuKeys] = static view => UseMenu(view, true),
        [StartWay.ContextMenuClick] = static view => UseContextMenu(view, false),
        [StartWay.ContextMenuKeys] = static view => UseContextMenu(view, true),
        [StartWay.PaletteClick] = static view => UsePalette(view, false),
        [StartWay.PaletteKeys] = static view => UsePalette(view, true),
        [StartWay.DoubleClick] = static view => UseExplorer(view, false),
        [StartWay.ExplorerEnter] = static view => UseExplorer(view, true),
        [StartWay.ButtonClick] = static view => UseButton(view, null),
        [StartWay.ButtonSpace] = static view => UseButton(view, PhysicalKey.Space),
        [StartWay.ButtonEnter] = static view => UseButton(view, PhysicalKey.Enter),
        [StartWay.Tile] = UseTile,
        [StartWay.Drop] = DropAsync,
        [StartWay.SecondStart] = StartAgain,
    };

    /// <summary>The form that a command opens takes the keyboard, and so does the page that follows its answer.</summary>
    /// <param name="way">How the command is started.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(StartWay.Shortcut)]
    [Arguments(StartWay.MenuClick)]
    [Arguments(StartWay.MenuKeys)]
    [Arguments(StartWay.ContextMenuClick)]
    [Arguments(StartWay.ContextMenuKeys)]
    [Arguments(StartWay.PaletteClick)]
    [Arguments(StartWay.PaletteKeys)]
    [Arguments(StartWay.DoubleClick)]
    [Arguments(StartWay.ExplorerEnter)]
    [Arguments(StartWay.ButtonClick)]
    [Arguments(StartWay.ButtonSpace)]
    [Arguments(StartWay.ButtonEnter)]
    [Arguments(StartWay.Tile)]
    [Arguments(StartWay.Drop)]
    [Arguments(StartWay.SecondStart)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FormAndPageTakeTheKeyboard(StartWay way) => Interface.RunAsync(async view =>
    {
        var (shell, answer) = (view.Shell, string.Empty);
        var held = await StartAsync(view, way, async () =>
        {
            answer = await FakeForm.ShowAsync(shell);
            _ = shell.Pages.Open(Orders, static () => new FakePage(Orders));
        });
        held.Release();
        await Interface.UntilAsync(() => shell.Dialogs.IsOpen);
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(Interface.Find<TextBox>(shell.Dialogs));
        Interface.Type(view, Sales);
        Interface.Press(view, PhysicalKey.Enter);
        await held.Completion;
        await Assert.That(answer).IsEqualTo(Sales);
        await Assert.That(shell.Pages.Current?.Key).IsEqualTo(Orders);
        Interface.Type(view, Sales);
        await Assert.That(((TextBox)shell.Pages.Current!.View).Text).IsEqualTo(Sales);
    });

    /// <summary>The page that a command opens after a file was chosen takes the keyboard.</summary>
    /// <param name="way">How the command is started.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(StartWay.Shortcut)]
    [Arguments(StartWay.MenuClick)]
    [Arguments(StartWay.PaletteKeys)]
    [Arguments(StartWay.DoubleClick)]
    [Arguments(StartWay.Tile)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PageAfterAFileTakesTheKeyboard(StartWay way) => Interface.RunAsync(async view =>
    {
        var shell = view.Shell;
        var chosen = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        shell.Files.Chooser = _ => chosen.Task;
        var held = await StartAsync(view, way, async () =>
        {
            if (await shell.Files.OpenAsync("Open a file", false) is { } path)
            {
                _ = shell.Pages.Open(path, () => new FakePage(path));
            }
        });
        held.Release();
        Dispatcher.UIThread.RunJobs();

        // Keys for the window of the system can also reach this one.
        Interface.Press(view, PhysicalKey.F8);
        chosen.SetResult(Orders);
        await held.Completion;
        await Assert.That(shell.Pages.Current?.Key).IsEqualTo(Orders);
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(shell.Pages.Current!.View);
    });

    /// <summary>Starts a command.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="way">How it is started.</param>
    /// <param name="last">What the command does when its wait ends.</param>
    /// <returns>The command, which waits.</returns>
    private static async Task<HeldCommand> StartAsync(MainView view, StartWay way, Func<Task> last)
    {
        var shell = view.Shell;
        var isButton = way is StartWay.Tile or StartWay.ButtonClick or StartWay.ButtonSpace or StartWay.ButtonEnter;
        await using var memory = SourceFactory.CreateMemory(1);
        if (way is not StartWay.Tile)
        {
            await shell.Sources.AddAsync(new FakeSession("shop", static parent => parent is null ? [new(CatalogKind.Table, Orders)] : []) { Language = memory.Dialect }, null);
            await Interface.UntilAsync(() => shell.Explorer.Nodes.Count > 1);
            _ = shell.Pages.Open(Sales, static () => new FakePage(Sales));
        }

        var held = HeldCommand.Create(view, last, isButton ? CommandIds.Connect : "held", CommandPlaces.ToolsMenu | CommandPlaces.RelationMenu | CommandPlaces.Activate);
        shell.Sources.Openers.Insert(0, async _ =>
        {
            await held.Start(last);
            return true;
        });
        await Ways[way](view);
        await Interface.UntilAsync(() => held.IsStarted);
        return held;
    }

    /// <summary>Presses the keys of the command.</summary>
    /// <param name="view">Main view.</param>
    /// <returns>A finished task.</returns>
    private static Task UseShortcut(MainView view)
    {
        Interface.Press(view, HeldCommand.Shortcut);
        return Task.CompletedTask;
    }

    /// <summary>Starts the command with a large button of the start page.</summary>
    /// <param name="view">Main view.</param>
    /// <returns>A finished task.</returns>
    private static Task UseTile(MainView view)
    {
        Interface.Click(view.Shell.Pages, "Connect");
        return Task.CompletedTask;
    }

    /// <summary>Starts the command with a button of the toolbar.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="key">Key for the button, or null for the mouse.</param>
    /// <returns>A finished task.</returns>
    private static Task UseButton(MainView view, PhysicalKey? key)
    {
        var button = Interface.Find<Button>(view, static button => Interface.NameOf(button) == ToolButton);
        if (key is { } pressed)
        {
            Interface.Focus(button);
            Interface.Press(view, pressed);
        }
        else
        {
            Interface.Click(button);
        }

        return Task.CompletedTask;
    }

    /// <summary>Starts the command in a menu of the toolbar.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="usesKeys">Whether the keyboard is used instead of the mouse.</param>
    /// <returns>A finished task.</returns>
    private static Task UseMenu(MainView view, bool usesKeys)
    {
        var tools = Interface.Find<Button>(view, static button => button.Content is "Tools");
        if (usesKeys)
        {
            Interface.Focus(tools);
            Interface.Press(view, PhysicalKey.Enter);
        }
        else
        {
            Interface.Click(tools);
        }

        Choose(view, usesKeys);
        return Task.CompletedTask;
    }

    /// <summary>Starts the command in the menu of a table in the explorer.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="usesKeys">Whether the keyboard is used instead of the mouse.</param>
    /// <returns>A finished task.</returns>
    private static Task UseContextMenu(MainView view, bool usesKeys)
    {
        var row = Interface.Find<ExplorerRow>(view, static row => row.DataContext is ExplorerNode { Name: Orders });
        Interface.Click(row, usesKeys ? MouseButton.Left : MouseButton.Right);
        if (usesKeys)
        {
            Interface.Press(view, PhysicalKey.ContextMenu);
        }

        Choose(view, usesKeys);
        return Task.CompletedTask;
    }

    /// <summary>Starts the command that opens a table in the explorer.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="usesKeys">Whether the keyboard is used instead of the mouse.</param>
    /// <returns>A finished task.</returns>
    private static Task UseExplorer(MainView view, bool usesKeys)
    {
        var row = Interface.Find<ExplorerRow>(view, static row => row.DataContext is ExplorerNode { Name: Orders });
        Interface.Click(row, count: usesKeys ? 1 : 1 + 1);
        if (usesKeys)
        {
            Interface.Press(view, PhysicalKey.Enter);
        }

        return Task.CompletedTask;
    }

    /// <summary>Starts the command in the palette.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="usesKeys">Whether the keyboard is used instead of the mouse for the entry.</param>
    /// <returns>A finished task.</returns>
    private static Task UsePalette(MainView view, bool usesKeys)
    {
        Interface.Click(view, "Search commands");
        Interface.Type(view, HeldCommand.Title);
        if (usesKeys)
        {
            Interface.Press(view, PhysicalKey.Enter);
        }
        else
        {
            Interface.Click(Interface.Find<ListBoxItem>(view.Shell.Dialogs));
        }

        return Task.CompletedTask;
    }

    /// <summary>Drops a file on the window.</summary>
    /// <param name="view">Main view.</param>
    /// <returns>Completion of the drop.</returns>
    private static async Task DropAsync(MainView view)
    {
        var window = TopLevel.GetTopLevel(view)!;
        var file = await window.StorageProvider.TryGetFileFromPathAsync(new(typeof(StartWayTests).Assembly.Location));
        using var data = new DataTransfer();
        data.Add(DataTransferItem.CreateFile(file!));
        var point = new Rect(view.Bounds.Size).Center;
        window.DragDrop(point, RawDragEventType.DragEnter, data, DragDropEffects.Copy);
        window.DragDrop(point, RawDragEventType.DragOver, data, DragDropEffects.Copy);
        window.DragDrop(point, RawDragEventType.Drop, data, DragDropEffects.Copy);
    }

    /// <summary>Starts the application again with a file, after the user has typed something in this window.</summary>
    /// <param name="view">Main view.</param>
    /// <returns>A finished task. The file is opened later.</returns>
    private static Task StartAgain(MainView view)
    {
        Interface.Type(view, "x");
        _ = new OtherStarts(view.Shell, (Window)TopLevel.GetTopLevel(view)!).OpenAsync(["/orders.csv"]);
        return Task.CompletedTask;
    }

    /// <summary>Chooses the command in the open menu.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="usesKeys">Whether the keyboard is used instead of the mouse.</param>
    private static void Choose(MainView view, bool usesKeys)
    {
        var window = TopLevel.GetTopLevel(view)!;
        if (!usesKeys)
        {
            Interface.Click(Interface.Find<MenuItem>(window, static item => item.Header is HeldCommand.Title));
            return;
        }

        for (var index = 0; index < MostKeys && Interface.Focused(view) is not MenuItem { Header: HeldCommand.Title }; index++)
        {
            Interface.Press(view, PhysicalKey.ArrowDown);
        }

        Interface.Press(view, PhysicalKey.Enter);
    }
}
