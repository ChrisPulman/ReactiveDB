// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;

namespace ReactiveDB.UI.Shell;

/// <summary>Commands that move through the application itself.</summary>
internal static class ShellCommands
{
    /// <summary>Control, or Command on macOS, together with Shift.</summary>
    private const KeyModifiers ControlShift = KeyModifiers.Control | KeyModifiers.Shift;

    /// <summary>Position of commands after the usual ones of their group.</summary>
    private const int LaterOrder = 10;

    /// <summary>Position of the commands that move a tab.</summary>
    private const int MoveOrder = 20;

    /// <summary>Registers the commands.</summary>
    /// <param name="shell">Application.</param>
    internal static void Register(AppShell shell)
    {
        RegisterView(shell);
        RegisterPages(shell);
        shell.Commands.AddShortcuts(
            new(CommandGroup.Open, "Enter", "Open the selected table, or expand an entry"),
            new(CommandGroup.Open, "Left or Right", "Collapse or expand an entry"),
            new(CommandGroup.Open, "Letters", "Go to the entry that starts with them"),
            new(CommandGroup.Names, "F2", "Rename the selected entry, where the source allows it"),
            new(CommandGroup.Names, "Delete", "Delete the selected entry, where the source allows it"),
            new(CommandGroup.Pages, "Enter", "Move from a tab into its page"),
            new(CommandGroup.Pages, "Delete", "Close the selected tab"),
            new(CommandGroup.Help, "Esc", "Close a dialog, or cancel what is running in the page"));
    }

    /// <summary>Copies text.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="text">Text.</param>
    /// <returns>Completion of the copy.</returns>
    internal static async Task CopyAsync(AppShell shell, string text)
    {
        if (TopLevel.GetTopLevel(shell.Pages)?.Clipboard is not { } clipboard)
        {
            return;
        }

        await clipboard.SetTextAsync(text);
        shell.Work.Report($"Copied {text}");
    }

    /// <summary>Registers commands for the window.</summary>
    /// <param name="shell">Application.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static void RegisterView(AppShell shell) => shell.Commands.Register(
        new("check-updates", "Check for updates", CommandGroup.Help, static target => target.Shell.Updates?.Check())
        {
            Tip = "Check for a new desktop version",
            Places = CommandPlaces.ToolsMenu,
            Applies = static target => target.Shell.Updates is not null,
        },
        new(CommandIds.Palette, "Search commands", CommandGroup.Help, static target => CommandPalette.ShowAsync(target.Shell))
        {
            Tip = "Find any command, table or page by name",
            Gesture = new(Key.P, ControlShift),
            IsGlobal = true,
        },
        new("shortcuts", "Show keyboard shortcuts", CommandGroup.Help, static target => ShortcutTable.ShowAsync(target.Shell))
        {
            Tip = "List every shortcut and what it does",
            Places = CommandPlaces.ToolsMenu,
            Gesture = new(Key.F1),
            IsGlobal = true,
        },
        new(CommandIds.Explorer, "Show or hide the explorer", CommandGroup.View, static target => target.Shell.ToggleExplorer?.Invoke())
        {
            Tip = "Give the page the whole width, or show the explorer on the left again",
            Places = CommandPlaces.ToolsMenu,
            Gesture = new(Key.B, KeyModifiers.Control),
            IsGlobal = true,
        },
        new("find-table", "Search tables and columns", CommandGroup.View, FindTable)
        {
            Order = 1,
            Tip = "Go to the search box of the explorer",
            Places = CommandPlaces.ToolsMenu,
            Gesture = new(Key.P, KeyModifiers.Control),
            IsGlobal = true,
        },
        new("next-area", "Move to the next area", CommandGroup.View, static target => AreaNavigator.Step(target.Shell, 1))
        {
            Order = LaterOrder,
            Tip = "Move between the explorer, the page and its results",
            Gesture = new(Key.F6),
            IsGlobal = true,
        },
        new("previous-area", "Move to the previous area", CommandGroup.View, static target => AreaNavigator.Step(target.Shell, -1))
        {
            Order = LaterOrder + 1,
            Tip = "Move between the results, the page and the explorer",
            Gesture = new(Key.F6, KeyModifiers.Shift),
            IsGlobal = true,
        });

    /// <summary>Registers commands for pages.</summary>
    /// <param name="shell">Application.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static void RegisterPages(AppShell shell) => shell.Commands.Register(
        Page("close-page", "Close page", 0, static (pages, page) => pages.CloseAsync(page)) with
        {
            Tip = "Close the page and ask about changes that are not saved",
            TitleFor = static target => target.Page is { } page ? $"Close page {page.Title.Value.Text}" : "Close page",
            Gesture = new(Key.W, KeyModifiers.Control),
            IsGlobal = true,
        },
        Page("close-others", "Close other pages", 1, static (pages, page) => pages.CloseAsync(Others(pages, page))) with
        {
            Tip = "Keep only this page",
            Applies = static target => target is { Page: not null, Shell.Pages.Items.Count: > 1 },
        },
        Page("close-pages", "Close all pages", 1, static (pages, _) => pages.CloseAsync([.. pages.Items])) with { Tip = "Close every page and keep the sources open" },
        Page("copy-page-name", "Copy page name", LaterOrder, null) with
        {
            Tip = "Copy the text of the tab",
            Run = static target => CopyAsync(target.Shell, target.Page!.Title.Value.Text),
        },
        Step("next-page", "Go to the next page", LaterOrder, 1) with
        {
            Tip = "Show the page to the right, or the first one after the last",
            Gesture = new(Key.PageDown, KeyModifiers.Control),
            OtherGesture = new(Key.Tab, KeyModifiers.Control),
        },
        Step("previous-page", "Go to the previous page", LaterOrder, -1) with
        {
            Tip = "Show the page to the left, or the last one before the first",
            Gesture = new(Key.PageUp, KeyModifiers.Control),
            OtherGesture = new(Key.Tab, ControlShift),
        },
        Move("move-page-left", "Move page to the left", MoveOrder, -1) with { Tip = "Change the order of the tabs", Gesture = new(Key.PageUp, ControlShift) },
        Move("move-page-right", "Move page to the right", MoveOrder, 1) with { Tip = "Change the order of the tabs", Gesture = new(Key.PageDown, ControlShift) });

    /// <summary>Lists every page except one.</summary>
    /// <param name="pages">Workspace.</param>
    /// <param name="kept">Page that stays open.</param>
    /// <returns>The other pages.</returns>
    private static List<IPage> Others(Workspace pages, IPage kept)
    {
        var others = new List<IPage>(pages.Items);
        _ = others.Remove(kept);
        return others;
    }

    /// <summary>Moves the keyboard to the search box of the explorer.</summary>
    /// <param name="target">Target.</param>
    private static void FindTable(CommandTarget target)
    {
        target.Shell.ShowExplorer?.Invoke();
        target.Shell.Explorer.FocusSearch();
    }

    /// <summary>Creates a command for a page and its tab menu.</summary>
    /// <param name="id">Identifier.</param>
    /// <param name="title">Name.</param>
    /// <param name="order">Position.</param>
    /// <param name="run">Action, or null when the caller sets it.</param>
    /// <returns>The command.</returns>
    private static AppCommand Page(string id, string title, int order, Func<Workspace, IPage, Task>? run) =>
        new(id, title, CommandGroup.Pages, target => run?.Invoke(target.Shell.Pages, target.Page!) ?? Task.CompletedTask)
        {
            Order = order,
            IsMain = true,
            Places = CommandPlaces.PageMenu,
            Applies = static target => target.Page is not null,
        };

    /// <summary>Creates a command that activates a neighboring page.</summary>
    /// <param name="id">Identifier.</param>
    /// <param name="title">Name.</param>
    /// <param name="order">Position.</param>
    /// <param name="offset">Direction.</param>
    /// <returns>The command.</returns>
    private static AppCommand Step(string id, string title, int order, int offset) => new(id, title, CommandGroup.Pages, target => target.Shell.Pages.Step(offset))
    {
        Order = order,
        IsGlobal = true,
        Applies = static target => target.Shell.Pages.CanStep,
    };

    /// <summary>Creates a command that moves a tab.</summary>
    /// <param name="id">Identifier.</param>
    /// <param name="title">Name.</param>
    /// <param name="order">Position.</param>
    /// <param name="offset">Direction.</param>
    /// <returns>The command.</returns>
    private static AppCommand Move(string id, string title, int order, int offset) =>
        new(id, title, CommandGroup.Pages, target => target.Shell.Pages.Move(target.Page!, PositionOf(target) + offset))
        {
            Order = order,
            IsGlobal = true,
            Applies = target => target.Page is not null && PositionOf(target) + offset is var to && to >= 0 && to < target.Shell.Pages.Items.Count,
        };

    /// <summary>Finds the position of the page of a command.</summary>
    /// <param name="target">Target.</param>
    /// <returns>Tab position, or -1.</returns>
    private static int PositionOf(CommandTarget target)
    {
        for (var index = 0; index < target.Shell.Pages.Items.Count; index++)
        {
            if (ReferenceEquals(target.Shell.Pages.Items[index], target.Page))
            {
                return index;
            }
        }

        return -1;
    }
}
