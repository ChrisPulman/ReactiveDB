// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Input;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Code;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Features.Queries;

/// <summary>Commands for the SQL editor in the active tab.</summary>
internal static class EditorCommands
{
    /// <summary>Order of commands for the text after those that run it.</summary>
    private const int TextOrder = 10;

    /// <summary>Order of commands that store the text.</summary>
    private const int SaveOrder = 20;

    /// <summary>Order of commands that open stored texts.</summary>
    private const int OpenOrder = 30;

    /// <summary>Explains what the commands need.</summary>
    private const string Missing = "Open a SQL editor first.";

    /// <summary>Registers the commands.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="files">SQL files.</param>
    /// <param name="saved">Queries with a name.</param>
    /// <param name="history">Executed scripts.</param>
    internal static void Register(AppShell shell, QueryFiles files, SavedQueries saved, QueryHistory history)
    {
        var format = new QueryFormat(shell.Work, shell.Steps);
        shell.Commands.Register(
            Create("run-script", "Run selection or script", static page => page.Query.Run()) with { Tip = "Run the selected text, or everything in the editor (F5)" },
            Create("run-statement", "Run the statement at the cursor", static page => page.Query.RunStatementAsync()) with { Tip = "Run only the statement at the cursor (Ctrl+Enter)" },
            InMenu(Create("find-text", "Find in the editor", static page => page.Query.ShowFind(false)))
                with { Order = TextOrder, Tip = "Find text or a pattern in the editor", Gesture = new(Key.F, KeyModifiers.Control) },
            InMenu(Create("replace-text", "Replace in the editor", static page => page.Query.ShowFind(true)))
                with { Order = TextOrder, Tip = "Find and change text in the editor", Gesture = new(Key.H, KeyModifiers.Control) },
            InMenu(Create("format-sql", "Format SQL", page => format.RunAsync(page.Query))) with
            {
                Order = TextOrder,
                Tip = "Give clauses and long lists their own lines. Words, names and values stay as they are",
                Gesture = new(Key.F, KeyModifiers.Alt | KeyModifiers.Shift),
            },
            InMenu(Create("save-sql", "Save SQL", files.SaveAsync)) with
            {
                Order = SaveOrder,
                Tip = "Save the text to its file or its named query",
                Gesture = new(Key.S, KeyModifiers.Control),
                TitleFor = static target => target.Page is QueryPage { File: not null } or QueryPage { Stored: not null } ? $"Save {target.Page.Title.Value.Text}" : "Save SQL…",
            },
            InMenu(Create("save-sql-as", "Save SQL as…", files.SaveAsAsync)) with
            {
                Order = SaveOrder,
                Tip = "Save the text to another file",
                Gesture = new(Key.S, KeyModifiers.Control | KeyModifiers.Shift),
            },
            InMenu(Create("save-query", "Save as a named query…", saved.SaveAsync)) with
            {
                Order = SaveOrder,
                Tip = "Named queries run with one click from the start page, the command search and the menu of their source",
            });
        shell.Commands.Register(
            new AppCommand("open-sql", "Open SQL file…", CommandGroup.Sources, _ => files.ChooseAsync()) { Order = OpenOrder, Tip = "Open a SQL script in an editor", Places = CommandPlaces.OpenMenu },
            new AppCommand("saved-queries", "Saved queries…", CommandGroup.Query, _ => saved.ShowAsync())
            {
                Order = OpenOrder,
                Tip = "Search, run, rename and delete queries with a name",
                Places = CommandPlaces.OpenMenu | CommandPlaces.EditorMenu | CommandPlaces.SourceMenu,
                Roles = StartRoles.Ask,
            },
            new AppCommand("query-history", "Query history…", CommandGroup.Query, history.ShowAsync)
            {
                Order = OpenOrder,
                Tip = "Search the scripts that were run, with their time, duration and rows",
                Gesture = new(Key.H, KeyModifiers.Control | KeyModifiers.Shift),
                Places = CommandPlaces.OpenMenu | CommandPlaces.EditorMenu | CommandPlaces.SourceMenu,
            },
            new AppCommand("function-reference", "Function reference…", CommandGroup.Help, ShowFunctionsAsync)
            {
                Tip = "Search and explain the functions of the selected source",
                Gesture = new(Key.F1, KeyModifiers.Shift),
                NeedsSource = true,
                Places = CommandPlaces.ToolsMenu | CommandPlaces.EditorMenu,
            });
    }

    /// <summary>Creates a command that needs an editor.</summary>
    /// <param name="id">Identity.</param>
    /// <param name="title">Text.</param>
    /// <param name="run">Action.</param>
    /// <returns>The command.</returns>
    private static AppCommand Create(string id, string title, Action<QueryPage> run) => new(id, title, CommandGroup.Query, target => run((QueryPage)target.Page!))
    {
        Applies = static target => target.Page is QueryPage,
        Requirement = Missing,
    };

    /// <summary>Creates a command that needs an editor.</summary>
    /// <param name="id">Identity.</param>
    /// <param name="title">Text.</param>
    /// <param name="run">Action.</param>
    /// <returns>The command.</returns>
    private static AppCommand Create(string id, string title, Func<QueryPage, Task> run) => new(id, title, CommandGroup.Query, target => run((QueryPage)target.Page!))
    {
        Applies = static target => target.Page is QueryPage,
        Requirement = Missing,
    };

    /// <summary>Lists a command in the menu above the editor.</summary>
    /// <param name="command">Command.</param>
    /// <returns>The changed command.</returns>
    private static AppCommand InMenu(AppCommand command) => command with { Places = CommandPlaces.EditorMenu };

    /// <summary>Shows the functions of a source and inserts the selected one.</summary>
    /// <param name="target">Source and page.</param>
    /// <returns>Completion of the dialog.</returns>
    private static async Task ShowFunctionsAsync(CommandTarget target)
    {
        var shell = target.Shell;
        var page = target.Page is QueryPage query && ReferenceEquals(query.Session, target.Source) ? query : null;
        var names = await SourceNames.Of(target.Source).ReadAsync();
        using var view = FunctionReference.Create(names.Functions, page?.Query.Assistant.FunctionAtCaret());
        var open = Build.Action("Open example", "Open an editor with the example", () =>
        {
            if (view.Selected is { Example.Length: > 0 } function)
            {
                shell.Dialogs.Dismiss();
                shell.OpenEditor?.Invoke(target.Source, function.Example, null);
            }
        });
        view.Changed = () => open.IsEnabled = view.Selected is { Example.Length: > 0 };
        view.Changed();
        var inserted = await shell.Dialogs.ShowAsync(
            $"Functions of {target.Source.Name}",
            view,
            page is null ? null : "Insert",
            page is null ? null : static (_, _) => Task.CompletedTask,
            new() { IsWide = true, Start = view.FocusSearch, Ready = view.IsSelected, Extra = [open] });
        if (!inserted || view.Selected is not { } selected)
        {
            // The keyboard returns to where the user was, which can be another place, because the functions of a server take a while.
            return;
        }

        page!.Insert(selected.Start);
        page.Focus();
    }
}
