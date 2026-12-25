// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Tests.Views;

namespace ReactiveDB.UI.Tests.Shell;

/// <summary>Keeps the command reference of the user guide equal to the commands of the application.</summary>
public sealed class CommandGuideTests
{
    /// <summary>Variable that writes the reference instead of comparing it, after commands have changed.</summary>
    private const string WriteVariable = "REACTIVEDB_UI_WRITE_GUIDE";

    /// <summary>Start of the reference.</summary>
    private const string Introduction = """
        # All commands

        This list has every command of ReactiveDB.UI, what it does, its shortcut and where to find it.
        Press Ctrl+Shift+P to search the same list in the application.
        On macOS, use Cmd in place of Ctrl, except for Ctrl+Space, Ctrl+Shift+Space, Ctrl+Tab, Ctrl+H and Ctrl+Shift+Q, which stay as they are.

        A command that does not suit the selected source, table or page is left out of the menus.
        Long menus keep the commands you need most on the first level and put the others in submenus named after the sections below.


        """;

    /// <summary>Menus with the names the guide uses.</summary>
    private static readonly (CommandPlaces Place, string Name)[] _places =
    [
        (CommandPlaces.NewMenu, "New"),
        (CommandPlaces.OpenMenu, "Open"),
        (CommandPlaces.SourceMenu, "Database"),
        (CommandPlaces.ToolsMenu, "Tools"),
        (CommandPlaces.EditorMenu, "menu above the editor"),
        (CommandPlaces.PageMenu, "right-click a tab"),
        (CommandPlaces.DatabaseMenu, "right-click an attached database"),
        (CommandPlaces.SchemaMenu, "right-click a schema"),
        (CommandPlaces.FolderMenu, "right-click a folder"),
        (CommandPlaces.RelationMenu, "right-click a table or view"),
        (CommandPlaces.ColumnMenu, "right-click a column"),
        (CommandPlaces.RoutineMenu, "right-click a function"),
        (CommandPlaces.ObjectMenu, "right-click a key, index or other object"),
    ];

    /// <summary>The guide lists every command with its effect, shortcut and place.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task GuideListsEveryCommand() => Interface.RunAsync(static async view =>
    {
        var expected = Reference(view.Shell.Commands);
        var path = Path.Combine(Root(), "docs", "ui-guide", "commands.md");
        if (Environment.GetEnvironmentVariable(WriteVariable) is { Length: > 0 })
        {
            await File.WriteAllTextAsync(path, expected);
        }

        var actual = await File.ReadAllTextAsync(path);
        await Assert.That(actual.ReplaceLineEndings("\n")).IsEqualTo(expected);
    });

    /// <summary>Every command explains itself, so that menus, the command search and the guide are complete.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CommandsHaveTips() => Interface.RunAsync(static async view =>
    {
        var missing = new List<string>();
        foreach (var command in view.Shell.Commands.All)
        {
            if (command.Tip.Length == 0)
            {
                missing.Add(command.Id);
            }
        }

        await Assert.That(string.Join(' ', missing)).IsEqualTo(string.Empty);
    });

    /// <summary>Finds the top of the repository.</summary>
    /// <returns>Folder.</returns>
    /// <exception cref="DirectoryNotFoundException">The tests run outside the repository.</exception>
    internal static string Root()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "ReactiveDB.slnx")))
        {
            folder = folder.Parent;
        }

        return folder?.FullName ?? throw new DirectoryNotFoundException("The repository was not found above the tests.");
    }

    /// <summary>Writes the reference.</summary>
    /// <param name="commands">Commands of the application.</param>
    /// <returns>Markdown.</returns>
    private static string Reference(CommandList commands)
    {
        var text = new StringBuilder(Introduction.ReplaceLineEndings("\n"));
        foreach (var group in Enum.GetValues<CommandGroup>())
        {
            var isEmpty = true;
            foreach (var command in commands.All)
            {
                if (command.Group != group)
                {
                    continue;
                }

                if (isEmpty)
                {
                    _ = text.Append(CultureInfo.InvariantCulture, $"## {CommandGroups.Name(group)}\n\n| Command | What it does | Shortcut | Where |\n| --- | --- | --- | --- |\n");
                    isEmpty = false;
                }

                _ = text.Append(CultureInfo.InvariantCulture, $"| {Cell(command.Title)} | {Keys(command.Tip)} | {Keys(command.Keys)} | {Places(command)} |\n");
            }

            if (!isEmpty)
            {
                _ = text.Append('\n');
            }
        }

        _ = text.Append("## Keys inside lists, tables and editors\n\n| Keys | What they do |\n| --- | --- |\n");
        var known = new HashSet<string>();
        foreach (var command in commands.All)
        {
            _ = known.Add(command.Title);
        }

        foreach (var shortcut in commands.Shortcuts())
        {
            if (!known.Contains(shortcut.Text))
            {
                _ = text.Append(CultureInfo.InvariantCulture, $"| {Keys(shortcut.Keys)} | {Cell(shortcut.Text)} |\n");
            }
        }

        return text.ToString();
    }

    /// <summary>Protects the borders of a table.</summary>
    /// <param name="text">Text.</param>
    /// <returns>Markdown.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Cell(string text) => text.Replace("|", "\\|", StringComparison.Ordinal);

    /// <summary>Names keys as on Windows and Linux.</summary>
    /// <param name="text">Keys, or a text with keys.</param>
    /// <returns>Markdown.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Keys(string text) => Cell(text.Replace("Cmd+", "Ctrl+", StringComparison.Ordinal).Replace("Option+", "Alt+", StringComparison.Ordinal));

    /// <summary>Lists the places of a command.</summary>
    /// <param name="command">Command.</param>
    /// <returns>Markdown.</returns>
    private static string Places(AppCommand command)
    {
        var places = command.Places;
        var names = new List<string>();
        if ((places & CommandPlaces.EntryMenus) == CommandPlaces.EntryMenus)
        {
            names.Add("right-click any entry");
            places &= ~CommandPlaces.EntryMenus;
        }

        foreach (var (place, name) in _places)
        {
            if ((places & place) != 0)
            {
                names.Add(name);
            }
        }

        return names.Count == 0 ? Page(command) : string.Join(", ", names);
    }

    /// <summary>Names the page that has a button or menu for a command that is in no other menu.</summary>
    /// <param name="command">Command.</param>
    /// <returns>Place.</returns>
    private static string Page(AppCommand command) => command switch
    {
        { Group: CommandGroup.Rows } => "table page: buttons, … or right-click a cell",
        { Id: "run-script" or "run-statement" } => "query page: Run",
        { Id: "theme-system" or "theme-light" or "theme-dark" } => "buttons at the top right",
        _ => "command search",
    };
}
