// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Stored;
using ReactiveDB.UI.Features.Queries;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features;

/// <summary>Adds SQL editors, SQL files, named queries and the history of executed scripts.</summary>
internal static class QueriesFeature
{
    /// <summary>Page kind of rows opened from the explorer.</summary>
    private const string RowsKind = "rows";

    /// <summary>Registers the commands.</summary>
    /// <param name="shell">Application.</param>
    internal static void Register(AppShell shell)
    {
        var pages = QueryPages.Create(shell);
        var queries = new StoredList<SavedQuery>(PathOf(shell, "queries.json"), StoredJson.Default.ListSavedQuery);
        var entries = new StoredList<HistoryEntry>(PathOf(shell, "history.json"), StoredJson.Default.ListHistoryEntry);
        shell.Owned.AddRange([queries, entries]);
        var saved = new SavedQueries(shell, pages, queries);
        var files = new QueryFiles(shell, pages, saved);
        var history = new QueryHistory(shell, pages, entries);
        pages.Finished = history.Add;
        pages.Save = files.SaveAsync;
        shell.Sources.Openers.Add(files.OpenAsync);
        shell.StartSections.Add(saved.CreateSection);
        RegisterNames(shell, pages);
        EditorCommands.Register(shell, files, saved, history);
        RowsKeeper.Register(shell);
        shell.Commands.AddEntries(CommandPlaces.SourceMenu, saved.Entries);
        shell.Commands.AddShortcuts(
            new(CommandGroup.Query, "F5", "Run the selection or the whole script"),
            new(CommandGroup.Query, "Ctrl+Enter", "Run the selection or the statement at the cursor"),
            new(CommandGroup.Query, "Ctrl+Space", "Propose names and words"),
            new(CommandGroup.Query, "Ctrl+Shift+Space", "Show the arguments of the function at the cursor"),
            new(CommandGroup.Query, "Esc", "Cancel the running query"),
            new(CommandGroup.Query, "Ctrl+F or Ctrl+H", "Find or replace text, also with regular expressions"),
            new(CommandGroup.Query, "F3 or Shift+F3", "Find the next or previous place"),
            new(CommandGroup.Query, "Ctrl+G", "Go to a line"),
            new(CommandGroup.Query, "Ctrl+/", "Comment or uncomment lines"),
            new(CommandGroup.Query, "Alt+Up or Alt+Down", "Move lines"),
            new(CommandGroup.Query, "Ctrl+D", "Duplicate the selection or line"),
            new(CommandGroup.Query, "Ctrl+Shift+K", "Delete lines"),
            new(CommandGroup.Query, "Ctrl+Plus or Ctrl+Minus", "Change the text size of editors"));
    }

    /// <summary>Finds a file beside the preferences.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="name">File name.</param>
    /// <returns>The path, or null when nothing is stored.</returns>
    private static string? PathOf(AppShell shell, string name) => shell.Settings.Folder is { } folder ? Path.Combine(folder, name) : null;

    /// <summary>Registers the commands that open editors or use names of the explorer.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="pages">Editors.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static void RegisterNames(AppShell shell, QueryPages pages) => shell.Commands.Register(
        new AppCommand(CommandIds.NewQuery, "New query", CommandGroup.Query, target => pages.OpenNew(target.Source))
        {
            IsMain = true,
            Tip = "Open an editor for the selected source",
            Gesture = new(Key.N, KeyModifiers.Control),
            NeedsSource = true,
            Places = CommandPlaces.SourceMenu,
            Roles = StartRoles.Ask | StartRoles.Design,
        },
        new AppCommand("query-rows", "Query rows", CommandGroup.Open, target => OpenRows(pages, target.Source, target.Relation!))
        {
            Tip = "Open an editor that selects the rows of this table",
            NeedsSource = true,
            Applies = static target => target.Relation is not null,
            Requirement = "Select a table or view first.",
            Places = CommandPlaces.RelationMenu | CommandPlaces.Activate,
        },
        new AppCommand("insert-name", "Insert name into the editor", CommandGroup.Names, static target => (target.Page as QueryPage)!.Insert(Names.Of(target.Source, target.Item)))
        {
            Tip = "Write the name where the cursor is. You can also drag the entry into the editor",
            NeedsSource = true,
            Applies = static target => target is { Item: not null, Page: QueryPage },
            Places = CommandPlaces.RelationMenu | CommandPlaces.ColumnMenu | CommandPlaces.RoutineMenu,
        },
        new AppCommand("copy-name", "Copy name", CommandGroup.Names, static target => ShellCommands.CopyAsync(target.Shell, Names.Of(target.Source, target.Item)))
        {
            Order = 1,
            Tip = "Copy the name as SQL writes it",
            NeedsSource = true,
            Applies = static target => target.Item is not null,
            Places = CommandPlaces.EntryMenus,
        });

    /// <summary>Opens the rows of a table once and runs the query.</summary>
    /// <param name="pages">Editors.</param>
    /// <param name="session">Source.</param>
    /// <param name="relation">Table or view.</param>
    private static void OpenRows(QueryPages pages, IDataSession session, CatalogItem relation)
    {
        var page = pages.Open(session, relation, PageKey.Of(RowsKind, session, relation), relation.Name, session.SelectSql(relation));
        if (page.Query.Current is null)
        {
            page.Query.Run();
        }
    }
}
