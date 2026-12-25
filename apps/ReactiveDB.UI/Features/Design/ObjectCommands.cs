// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Admin;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Design;

namespace ReactiveDB.UI.Features.Design;

/// <summary>Commands that create, change, rename and delete the entries of a source.</summary>
internal static class ObjectCommands
{
    /// <summary>Command that changes the definition of an entry.</summary>
    internal const string Change = "change-entry";

    /// <summary>Menus that offer new entries.</summary>
    private const CommandPlaces New = CommandPlaces.NewMenu | CommandPlaces.SourceMenu | CommandPlaces.DatabaseMenu | CommandPlaces.SchemaMenu | CommandPlaces.FolderMenu;

    /// <summary>Menus of single entries.</summary>
    private const CommandPlaces Entries = CommandPlaces.SchemaMenu | CommandPlaces.RelationMenu | CommandPlaces.ColumnMenu | CommandPlaces.RoutineMenu | CommandPlaces.ObjectMenu;

    /// <summary>Position after the commands that start new entries.</summary>
    private const int Last = 9;

    /// <summary>Registers the commands.</summary>
    /// <param name="shell">Application.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static void Register(AppShell shell) => shell.Commands.Register([.. Creating(), .. Parts(), .. Opening(), .. Changing()]);

    /// <summary>Opens the dialog or the section that changes an entry.</summary>
    /// <param name="target">Selected entry.</param>
    /// <returns>Completion of the work.</returns>
    internal static Task ChangeAsync(CommandTarget target)
    {
        var (shell, session, item) = (target.Shell, target.Source, target.Item!);
        switch (item.Kind)
        {
            case CatalogKind.View:
            {
                return ViewForm.ChangeAsync(shell, session, item);
            }

            case CatalogKind.Sequence:
            {
                return SequenceForm.ChangeAsync(shell, session, item);
            }

            case CatalogKind.Routine:
            {
                return RoutineForm.ChangeAsync(shell, session, item);
            }

            case CatalogKind.Table or CatalogKind.Column:
            {
                _ = shell.OpenTable(session, item.Kind is CatalogKind.Column ? Table(item) : item, SectionIds.Structure);
                return Task.CompletedTask;
            }

            default:
            {
                return PartDialog.ShowAsync(shell, session, Table(item), DesignPart.Table, item);
            }
        }
    }

    /// <summary>Reports whether an entry can be changed.</summary>
    /// <param name="target">Selected entry.</param>
    /// <returns>Whether a dialog or section exists for it.</returns>
    internal static bool CanChange(CommandTarget target) =>
        IsOwn(target) && target.Item!.Kind is not (CatalogKind.Source or CatalogKind.Database or CatalogKind.Schema or CatalogKind.Folder or CatalogKind.Operation);

    /// <summary>Reports whether an entry can be deleted.</summary>
    /// <param name="target">Selected entry.</param>
    /// <returns>Whether statements for it exist.</returns>
    internal static bool CanDrop(CommandTarget target) => CanChange(target) || (IsOwn(target) && target.Item is { Kind: CatalogKind.Schema } schema && !IsFixed(target.Source, schema));

    /// <summary>Reports whether an entry can get another name.</summary>
    /// <param name="target">Selected entry.</param>
    /// <returns>Whether statements for it exist.</returns>
    internal static bool CanRename(CommandTarget target) => IsOwn(target) && RenamePlan.Fits(target.Source, target.Item!);

    /// <summary>Lists the commands that create entries of a schema.</summary>
    /// <returns>The commands.</returns>
    private static IEnumerable<AppCommand> Creating()
    {
        yield return new("new-view", "New view…", CommandGroup.New, ViewForm.CreateAsync)
        {
            Tip = "Store a query that can be used like a table",
            NeedsSource = true,
            Accepts = DesignAccess.CanChange,
            Applies = static target => Fits(target, CatalogKind.View),
            Places = New,
        };
        yield return new("new-sequence", "New sequence…", CommandGroup.New, SequenceForm.CreateAsync)
        {
            Tip = "Hand out numbers, for example for new rows",
            NeedsSource = true,
            Accepts = static session => DesignAccess.Has(session, DialectFeatures.Sequences) || (session is ProviderSession { IsMariaDb: true } && DesignAccess.CanChange(session)),
            Applies = static target => Fits(target, CatalogKind.Sequence) && !IsAttached(target),
            Places = New,
        };
        yield return new("new-function", "New function…", CommandGroup.New, RoutineForm.CreateAsync)
        {
            Tip = "Store a calculation or query under a name",
            NeedsSource = true,
            Accepts = static session => DesignAccess.Has(session, DialectFeatures.Macros | DialectFeatures.Routines),
            Applies = static target => Fits(target, CatalogKind.Routine) && !IsAttached(target),
            Places = New,
        };
        yield return new("new-schema", "New schema…", CommandGroup.New, SchemaForm.CreateAsync)
        {
            Order = Last,
            TitleFor = static target => $"New {SchemaForm.Noun(target.Session)}…",
            Tip = "Keep tables that belong together apart from others",
            NeedsSource = true,
            Accepts = static session => DesignAccess.Has(session, DialectFeatures.Schemas),
            Places = CommandPlaces.NewMenu | CommandPlaces.SourceMenu | CommandPlaces.DatabaseMenu,
        };
    }

    /// <summary>Lists the commands that create parts of a table.</summary>
    /// <returns>The commands.</returns>
    private static IEnumerable<AppCommand> Parts()
    {
        yield return new("new-index", "New index…", CommandGroup.Design, static target => AddAsync(target, DesignPart.Indexes))
        {
            Tip = "Find and sort rows faster by some columns",
            NeedsSource = true,
            Accepts = DesignAccess.CanChange,
            Applies = static target => IsInTable(target, CatalogKind.Index) && !IsAttached(target),
            Places = CommandPlaces.RelationMenu | CommandPlaces.ColumnMenu | CommandPlaces.FolderMenu,
        };
        yield return new("new-trigger", "New trigger…", CommandGroup.Design, static target => AddAsync(target, DesignPart.Triggers))
        {
            Tip = "Run statements whenever rows of this table change",
            NeedsSource = true,
            Accepts = static session => DesignAccess.Has(session, DialectFeatures.Triggers),
            Applies = CanTrigger,
            Places = CommandPlaces.RelationMenu | CommandPlaces.FolderMenu,
        };
        yield return new("word-search-index", "Word search index…", CommandGroup.Design, FullTextForm.ShowAsync)
        {
            Order = 1,
            Tip = "Index the words in text columns, or delete that index",
            NeedsSource = true,
            Accepts = static session => session is NativeSession && DesignAccess.CanChange(session),
            Applies = static target => FullTextIndex.Fits(target.Source, target.Relation),
            Places = CommandPlaces.RelationMenu,
        };
        yield return new("search-words", "Search words…", CommandGroup.Query, FullTextForm.SearchAsync)
        {
            Order = Last,
            Tip = "Find the rows that match words best",
            NeedsSource = true,
            Accepts = static session => session is NativeSession,
            Applies = static target => target.Shell.OpenEditor is not null && FullTextIndex.Fits(target.Source, target.Relation),
            Places = CommandPlaces.RelationMenu,
        };
    }

    /// <summary>Lists the commands that show and compare entries.</summary>
    /// <returns>The commands.</returns>
    private static IEnumerable<AppCommand> Opening()
    {
        yield return new("open-entry", "Show details", CommandGroup.Open, ObjectPage.Open)
        {
            Tip = "Show the details and the definition",
            NeedsSource = true,
            Accepts = static session => session.Catalog is not null,
            Applies = static target => target.Item?.Kind is CatalogKind.Sequence or CatalogKind.Routine or CatalogKind.Index or CatalogKind.Trigger,
            Places = CommandPlaces.RoutineMenu | CommandPlaces.ObjectMenu | CommandPlaces.Activate,
        };
        yield return new("open-structure", "Show in structure", CommandGroup.Open, static target => target.Shell.OpenTable(target.Source, Table(target.Item!), SectionIds.Structure))
        {
            Tip = "Show the structure of the table",
            NeedsSource = true,
            Accepts = static session => session.Catalog is not null,
            Applies = static target => target.Item is { Owner: not null, Kind: CatalogKind.Column or CatalogKind.Key or CatalogKind.ForeignKey or CatalogKind.Check },
            Places = CommandPlaces.ColumnMenu | CommandPlaces.ObjectMenu | CommandPlaces.Activate,
        };
        yield return new("compare-structure", "Compare structure with…", CommandGroup.Design, CompareForm.ShowAsync)
        {
            Tip = "Find what differs from another table, schema or database, and write a script that makes them equal",
            NeedsSource = true,
            Accepts = static session => session.Catalog is not null,
            Applies = static target => CompareForm.Accepts(target.Item),
            Places = CommandPlaces.RelationMenu | CommandPlaces.SchemaMenu | CommandPlaces.DatabaseMenu | CommandPlaces.SourceMenu | CommandPlaces.ToolsMenu,
            Roles = StartRoles.Design,
        };
    }

    /// <summary>Lists the commands that change and delete entries.</summary>
    /// <returns>The commands.</returns>
    private static IEnumerable<AppCommand> Changing()
    {
        yield return new(Change, "Change…", CommandGroup.Design, ChangeAsync)
        {
            IsMain = true,
            Order = -1,
            TitleFor = static target => target.Item?.Kind is CatalogKind.Table or CatalogKind.Column ? "Change structure" : "Change…",
            Tip = "Change the definition",
            NeedsSource = true,
            Accepts = DesignAccess.CanChange,
            Applies = CanChange,
            Places = Entries,
        };
        yield return new(CommandIds.Rename, "Rename…", CommandGroup.Names, RenameForm.ShowAsync)
        {
            IsMain = true,
            Tip = "Change the name and see what uses it",
            NeedsSource = true,
            Accepts = DesignAccess.CanChange,
            Applies = CanRename,
            Places = Entries,
        };
        yield return new("delete-rows", "Delete all rows…", CommandGroup.Rows, RemovalDialogs.DeleteRowsAsync)
        {
            Order = 1,
            Tip = "Empty the table and keep its structure",
            NeedsSource = true,
            Accepts = DesignAccess.CanChange,
            Applies = static target => IsOwn(target) && target.Relation is { Kind: CatalogKind.Table },
            Places = CommandPlaces.RelationMenu,
        };
        yield return new(CommandIds.Drop, "Delete…", CommandGroup.Names, RemovalDialogs.DropAsync)
        {
            IsMain = true,
            Order = Last,
            TitleFor = static target => target.Item is { } item ? $"Delete {DesignText.Kind(item)}…" : "Delete…",
            Tip = "See what is lost and what uses it, then delete it",
            NeedsSource = true,
            Accepts = DesignAccess.CanChange,
            Applies = CanDrop,
            Places = Entries,
        };
    }

    /// <summary>Reports whether new entries of a kind belong to the selected place.</summary>
    /// <param name="target">Selected entry.</param>
    /// <param name="kind">Kind of the new entry.</param>
    /// <returns>Whether the menu of the place offers it.</returns>
    private static bool Fits(CommandTarget target, CatalogKind kind) => target.Item is not { Kind: CatalogKind.Folder } folder || (folder.Owner is null && folder.Contents == kind);

    /// <summary>Reports whether every database has a schema, so that it cannot be deleted.</summary>
    /// <param name="session">Source.</param>
    /// <param name="schema">Schema.</param>
    /// <returns>Whether it is the main schema.</returns>
    private static bool IsFixed(IDataSession session, CatalogItem schema) =>
        session is NativeSession ? schema.Name == NativeReader.MainSchema : session.Dialect == SqlDialects.SqlServer && schema.Name == SqlServerAccess.Owner;

    /// <summary>Reports whether the selected entry can be changed at all.</summary>
    /// <param name="target">Selected entry.</param>
    /// <returns>Whether it exists and belongs to a source that can be changed.</returns>
    private static bool IsOwn(CommandTarget target) => target is { Session: { } session, Item: { } item } && DesignAccess.Reason(session, item) is null;

    /// <summary>Reports whether the selected entry belongs to an attached database.</summary>
    /// <param name="target">Selected entry.</param>
    /// <returns>Whether it does.</returns>
    private static bool IsAttached(CommandTarget target) => target.Session is { } session && DesignAccess.IsAttached(session.Dialect, target.Item);

    /// <summary>Reports whether an entry can have a trigger. PostgreSQL allows none for a materialized view.</summary>
    /// <param name="target">Entry.</param>
    /// <returns>Whether it can.</returns>
    private static bool CanTrigger(CommandTarget target) => target.Item?.Kind is not CatalogKind.Column && !StoredView.Is(target.Item)
        && (IsInTable(target, CatalogKind.Trigger) || (IsOwn(target) && target.Relation is not null));

    /// <summary>Reports whether a new part can be added at the selected entry.</summary>
    /// <param name="target">Selected entry.</param>
    /// <param name="contents">Kind of the part.</param>
    /// <returns>Whether it is a table, a column, or the folder of such parts.</returns>
    private static bool IsInTable(CommandTarget target, CatalogKind contents) => IsOwn(target) && target.Item switch
    {
        { Kind: CatalogKind.Table or CatalogKind.Column } => true,
        { Kind: CatalogKind.Folder, Owner: not null } folder => folder.Contents == contents,
        _ => false,
    };

    /// <summary>Asks for a new part of the selected table. An index starts with the selected column.</summary>
    /// <param name="target">Table, column or folder.</param>
    /// <param name="part">Kind of part.</param>
    /// <returns>Completion of the dialog.</returns>
    private static Task AddAsync(CommandTarget target, DesignPart part)
    {
        var item = target.Item!;
        string[] chosen = item.Kind is CatalogKind.Column ? [item.Name] : [];
        return PartDialog.ShowAsync(target.Shell, target.Source, Table(item), part, null, chosen);
    }

    /// <summary>Gets the table that owns an entry.</summary>
    /// <param name="item">Table, view, or part of one.</param>
    /// <returns>The table.</returns>
    private static CatalogItem Table(CatalogItem item) => item.IsRelation ? item : new(CatalogKind.Table, item.Owner!, item.Schema, null, item.Database);
}
