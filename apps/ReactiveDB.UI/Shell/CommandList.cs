// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Shell;

/// <summary>Holds every registered command and builds menus, shortcuts and the command palette from them.</summary>
/// <param name="shell">Application.</param>
internal sealed class CommandList(AppShell shell)
{
    /// <summary>Points that place commands before tables, recent sources and pages with similar names.</summary>
    private const int CommandBoost = 4;

    /// <summary>Longest text of a menu entry. A menu has a largest width, so a longer text would push the shortcuts and arrows of all entries beyond its edge.</summary>
    private const int MaximumText = 40;

    /// <summary>Commands in menu order.</summary>
    private readonly List<AppCommand> _commands = [];

    /// <summary>Changing choices, such as recent sources.</summary>
    private readonly List<(CommandPlaces Places, Func<CommandPlaces, CommandTarget, IReadOnlyList<PaletteEntry>> Entries)> _entries = [];

    /// <summary>Commands that run, with their targets and courses of events.</summary>
    private readonly List<(AppCommand Command, CommandTarget Target, object? Course)> _running = [];

    /// <summary>Keys handled by controls.</summary>
    private readonly List<Shortcut> _shortcuts = [];

    /// <summary>Gets every command in menu order.</summary>
    internal IReadOnlyList<AppCommand> All => _commands;

    /// <summary>Adds commands. A command replaces an earlier one with the same identifier.</summary>
    /// <param name="commands">Commands.</param>
    internal void Register(params ReadOnlySpan<AppCommand> commands)
    {
        foreach (var command in commands)
        {
            _ = _commands.RemoveAll(existing => existing.Id == command.Id);
            var index = _commands.Count;
            while (index > 0 && Precedes(command, _commands[index - 1]))
            {
                index--;
            }

            _commands.Insert(index, command);
        }

        static bool Precedes(AppCommand left, AppCommand right) =>
            left.Group < right.Group || (left.Group == right.Group && left.Order < right.Order);
    }

    /// <summary>Adds choices that change while the application runs. The palette always lists them.</summary>
    /// <param name="places">Menus that also list them, below the commands.</param>
    /// <param name="entries">Creates the current choices.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void AddEntries(CommandPlaces places, Func<IReadOnlyList<PaletteEntry>> entries) => AddEntries(places, (_, _) => entries());

    /// <summary>Adds choices that depend on the menu and its target. The palette always lists them.</summary>
    /// <param name="places">Menus that also list them, below the commands.</param>
    /// <param name="entries">Creates the current choices for a menu, or for the palette when the place is <see cref="CommandPlaces.None"/>.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void AddEntries(CommandPlaces places, Func<CommandPlaces, CommandTarget, IReadOnlyList<PaletteEntry>> entries) => _entries.Add((places, entries));

    /// <summary>Lists keys that controls handle themselves in the shortcut table.</summary>
    /// <param name="shortcuts">Keys and their effect.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void AddShortcuts(params ReadOnlySpan<Shortcut> shortcuts) => _shortcuts.AddRange(shortcuts);

    /// <summary>Finds a command.</summary>
    /// <param name="id">Identifier.</param>
    /// <returns>The command, or null.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal AppCommand? Find(string id) => _commands.Find(command => command.Id == id);

    /// <summary>Runs a command by its identifier.</summary>
    /// <param name="id">Identifier.</param>
    /// <param name="target">Target, or null for the current one.</param>
    /// <returns>Completion of the command. Failures are published.</returns>
    internal Task RunAsync(string id, CommandTarget? target = null) => Find(id) is { } command ? RunAsync(command, target ?? shell.Target) : Task.CompletedTask;

    /// <summary>Runs a command, asking for a source when it needs another one than the target offers. Whoever starts a slow command again waits for it, so its earlier start is not late.</summary>
    /// <param name="command">Command.</param>
    /// <param name="target">Target.</param>
    /// <returns>Completion of the command. Failures are published.</returns>
    internal async Task RunAsync(AppCommand command, CommandTarget target)
    {
        shell.Steps.Begin();
        foreach (var earlier in _running)
        {
            if (ReferenceEquals(earlier.Command, command) && earlier.Target == target)
            {
                shell.Steps.Continue(earlier.Course);
            }
        }

        var running = (command, target, shell.Steps.Course);
        _running.Add(running);
        try
        {
            if (await ResolveAsync(command, target) is { } resolved)
            {
                await command.Run(resolved);
            }
        }
        catch (Exception error)
        {
            shell.Work.Report(error);
        }
        finally
        {
            _ = _running.Remove(running);
        }
    }

    /// <summary>Finds the first command of a place that applies to a target.</summary>
    /// <param name="place">Single place.</param>
    /// <param name="target">Target.</param>
    /// <returns>The command, or null.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal AppCommand? First(CommandPlaces place, CommandTarget target) => _commands.Find(command => (command.Places & place) != 0 && command.IsReady(target));

    /// <summary>Runs the command of a shortcut.</summary>
    /// <param name="key">Pressed key.</param>
    /// <param name="modifiers">Held modifiers.</param>
    /// <param name="global">Whether only shortcuts that precede the focused control are considered.</param>
    /// <returns>Whether the keys belong to a command.</returns>
    internal bool HandleKey(Key key, KeyModifiers modifiers, bool global)
    {
        AppCommand? first = null;
        var target = shell.Target;
        foreach (var command in _commands)
        {
            if (command.IsGlobal != global || !command.Matches(key, modifiers))
            {
                continue;
            }

            if (command.IsReady(target))
            {
                first = command;
                break;
            }

            first ??= command.NeedsSource || command.Requirement is not null ? command : null;
        }

        if (first is null)
        {
            return false;
        }

        _ = RunAsync(first, target);
        return true;
    }

    /// <summary>Builds a menu.</summary>
    /// <param name="place">Menu.</param>
    /// <param name="target">Target named in the titles.</param>
    /// <returns>Items with separators between groups, and with submenus when there are many.</returns>
    internal List<Control> Menu(CommandPlaces place, CommandTarget target)
    {
        var commands = new List<(AppCommand Command, MenuItem Item)>();
        foreach (var command in _commands)
        {
            if ((command.Places & place) != 0 && Item(command, target) is { } item)
            {
                commands.Add((command, item));
            }
        }

        var items = MenuLayout.Arrange(commands);

        foreach (var (places, entries) in _entries)
        {
            if ((places & place) != 0 && entries(place, target) is { Count: > 0 } choices)
            {
                AddEntries(items, choices);
            }
        }

        return items;
    }

    /// <summary>Builds the context menu of an explorer entry, with the commands of its source in a submenu.</summary>
    /// <param name="target">Entry.</param>
    /// <returns>Items.</returns>
    internal List<Control> ContextMenu(CommandTarget target)
    {
        if (target.Item is not { } entry)
        {
            return Menu(CommandPlaces.SourceMenu, target);
        }

        var items = Menu(PlaceOf(entry.Kind), target);
        var source = Menu(CommandPlaces.SourceMenu, target with { Item = null });
        if (source.Count == 0)
        {
            return items;
        }

        if (items.Count != 0)
        {
            items.Add(new Separator());
        }

        items.Add(new MenuItem { Header = MenuText(target.Source.Name, false), ItemsSource = source });
        return items;
    }

    /// <summary>Lists every command and changing choice for the palette.</summary>
    /// <param name="target">Target named in the entries.</param>
    /// <returns>Entries in menu order.</returns>
    internal List<PaletteEntry> Entries(CommandTarget target)
    {
        var entries = new List<PaletteEntry>(_commands.Count);
        foreach (var command in _commands)
        {
            if (IsUseless(command, target))
            {
                continue;
            }

            var ready = command.IsReady(target) || (command.NeedsSource && command.Requirement is null);
            var detail = command.NeedsSource && command.IsReady(target) ? TargetName(command, target) : CommandGroups.Name(command.Group);
            entries.Add(new(command.TitleOf(target), ready ? detail : command.Requirement ?? detail, Icons.Command, () => RunAsync(command, target))
            {
                Keys = command.Keys,
                OtherTitle = command.Title,
                Tip = command.Tip,
                IsReady = ready,
                Boost = ready ? CommandBoost : -CommandBoost,
            });
        }

        foreach (var (_, provider) in _entries)
        {
            entries.AddRange(provider(CommandPlaces.None, target));
        }

        return entries;
    }

    /// <summary>Lists every shortcut.</summary>
    /// <returns>Shortcuts ordered by group.</returns>
    internal List<Shortcut> Shortcuts()
    {
        var result = new List<Shortcut>();
        foreach (var group in Enum.GetValues<CommandGroup>())
        {
            foreach (var command in _commands)
            {
                if (command.Group == group && command.Keys.Length != 0)
                {
                    result.Add(new(group, command.Keys, command.Title));
                }
            }

            foreach (var shortcut in _shortcuts)
            {
                if (shortcut.Group == group)
                {
                    result.Add(shortcut with { Keys = Gestures.Local(shortcut.Keys) });
                }
            }
        }

        return result;
    }

    /// <summary>Names what a command acts on. One that no menu of the selected entry offers uses the whole source.</summary>
    /// <param name="command">Command.</param>
    /// <param name="target">Target.</param>
    /// <returns>The name.</returns>
    private static string TargetName(AppCommand command, CommandTarget target)
    {
        const CommandPlaces whole = CommandPlaces.SourceMenu | CommandPlaces.DatabaseMenu | CommandPlaces.SchemaMenu;
        var isWhole = target.Item is { } item && (command.Places & whole) != 0 && (command.Places & (PlaceOf(item.Kind) | CommandPlaces.PageMenu)) == 0;
        return isWhole ? target.Session?.Name ?? string.Empty : target.Name;
    }

    /// <summary>Selects the menu of a catalog entry.</summary>
    /// <param name="kind">Entry kind.</param>
    /// <returns>The menu.</returns>
    private static CommandPlaces PlaceOf(CatalogKind kind) => kind switch
    {
        CatalogKind.Source => CommandPlaces.SourceMenu,
        CatalogKind.Database => CommandPlaces.DatabaseMenu,
        CatalogKind.Schema => CommandPlaces.SchemaMenu,
        CatalogKind.Folder => CommandPlaces.FolderMenu,
        CatalogKind.Table or CatalogKind.View => CommandPlaces.RelationMenu,
        CatalogKind.Column => CommandPlaces.ColumnMenu,
        CatalogKind.Routine => CommandPlaces.RoutineMenu,
        _ => CommandPlaces.ObjectMenu,
    };

    /// <summary>Appends changing choices to a menu.</summary>
    /// <param name="items">Menu.</param>
    /// <param name="choices">Choices.</param>
    private static void AddEntries(List<Control> items, IReadOnlyList<PaletteEntry> choices)
    {
        if (items.Count != 0)
        {
            items.Add(new Separator());
        }

        foreach (var choice in choices)
        {
            var item = Build.Command(MenuText(choice.Title, true), () => Post(choice.Run), choice.IsReady);
            Explain(item, choice.Title, choice.Detail);
            items.Add(item);
        }
    }

    /// <summary>Creates the text of a menu entry. A long title is shortened, and names with underscores are not read as access keys.</summary>
    /// <param name="title">Title.</param>
    /// <param name="keepsEnd">Whether the middle is left out instead of the end. The end of a source tells its place, which can be all that differs.</param>
    /// <returns>Menu text.</returns>
    private static string MenuText(string title, bool keepsEnd)
    {
        const int half = MaximumText / 2;
        var text = (title.Length > MaximumText, keepsEnd) switch
        {
            (false, _) => title,
            (_, true) => $"{title.AsSpan(0, half).TrimEnd()}…{title.AsSpan(title.Length - half).TrimStart()}",
            _ => $"{title.AsSpan(0, MaximumText).TrimEnd()}…",
        };
        return text.Replace("_", "__", StringComparison.Ordinal);
    }

    /// <summary>Explains a menu entry, with the complete title when the menu shortens it.</summary>
    /// <param name="item">Entry.</param>
    /// <param name="title">Title.</param>
    /// <param name="tip">Explanation, which can be empty.</param>
    private static void Explain(MenuItem item, string title, string tip)
    {
        var text = title.Length > MaximumText ? $"{title}{Environment.NewLine}{tip}".TrimEnd() : tip;
        if (text.Length != 0)
        {
            ToolTip.SetTip(item, text);
        }
    }

    /// <summary>Tells whether a command does not apply and cannot explain what to select, so that the palette leaves it out like the menus do.</summary>
    /// <param name="command">Command.</param>
    /// <param name="target">Target.</param>
    /// <returns>Whether it is left out.</returns>
    private static bool IsUseless(AppCommand command, CommandTarget target) =>
        command is { NeedsSource: true, Requirement: null } && target.Session is { } session && command.Accepts(session) && !command.Applies(target);

    /// <summary>Runs an action after the menu has closed, so that the closing menu does not take the keyboard back.</summary>
    /// <param name="run">Action.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static void Post(Func<Task> run) => Dispatcher.UIThread.Post(static state => _ = ((Func<Task>)state!)(), run, DispatcherPriority.Input);

    /// <summary>Creates a menu item.</summary>
    /// <param name="command">Command.</param>
    /// <param name="target">Target.</param>
    /// <returns>The item, or null when the command has no meaning for the target.</returns>
    private MenuItem? Item(AppCommand command, CommandTarget target)
    {
        var ready = command.IsReady(target) || (command.NeedsSource && target.Session is null);
        var isForeign = target.Session is { } session && command.NeedsSource && !command.Accepts(session);
        if (!ready && (isForeign || command.Requirement is null))
        {
            return null;
        }

        var title = command.TitleOf(target);
        var item = Build.Command(MenuText(title, false), () => Post(() => RunAsync(command, target)), ready);
        item.InputGesture = command.Gesture;
        Explain(item, title, ready ? command.Tip : command.Requirement!);

        return item;
    }

    /// <summary>Makes sure that a command has the source it needs.</summary>
    /// <param name="command">Command.</param>
    /// <param name="target">Requested target.</param>
    /// <returns>A suitable target, or null after explaining what is missing.</returns>
    private async Task<CommandTarget?> ResolveAsync(AppCommand command, CommandTarget target)
    {
        var resolved = target;
        if (command.NeedsSource && (target.Session is not { } session || !command.Accepts(session)))
        {
            if (await ChooseSourceAsync(command) is not { } chosen)
            {
                return null;
            }

            resolved = target with { Session = chosen, Item = null };
        }

        if (command.Applies(resolved))
        {
            return resolved;
        }

        shell.Work.Report(command.Requirement ?? $"\"{command.Title}\" does not apply here.");
        return null;
    }

    /// <summary>Selects the only suitable source, or asks when there are several.</summary>
    /// <param name="command">Command.</param>
    /// <returns>The source, or null.</returns>
    private async Task<IDataSession?> ChooseSourceAsync(AppCommand command)
    {
        var suitable = new List<IDataSession>();
        foreach (var session in shell.Sources.Items)
        {
            if (command.Accepts(session))
            {
                suitable.Add(session);
            }
        }

        if (suitable.Count > 1)
        {
            return await SourcePicker.ChooseAsync(shell, command.Title, suitable);
        }

        if (suitable.Count == 1)
        {
            return suitable[0];
        }

        shell.Work.Report(shell.Sources.Items.Count == 0
            ? $"Open a database or data file first, then choose \"{command.Title}\" again."
            : $"None of the open sources supports \"{command.Title}\".");
        return null;
    }
}
