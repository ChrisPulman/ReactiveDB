// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Features.Transfer;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features;

/// <summary>Imports data files as tables and exports the rows of queries.</summary>
internal static class TransferFeature
{
    /// <summary>Position of the command that exports several tables.</summary>
    private const int SeveralOrder = 2;

    /// <summary>Position of the commands that copy tables.</summary>
    private const int CopyOrder = 3;

    /// <summary>Position of the comparison.</summary>
    private const int CompareOrder = 4;

    /// <summary>Position of the commands for a whole database.</summary>
    private const int FolderOrder = 5;

    /// <summary>Position of the command that shows exported files.</summary>
    private const int ReportOrder = 9;

    /// <summary>Registers the commands.</summary>
    /// <param name="shell">Application.</param>
    internal static void Register(AppShell shell)
    {
        RegisterImport(shell);
        var report = new FilesReport(shell);
        RegisterExport(shell, report);
        RegisterCopy(shell);
        RegisterCompare(shell);
        RegisterFolders(shell, report);
        shell.DropFiles = paths => FileDrop.AcceptAsync(shell, paths);
    }

    /// <summary>Selects the source of a table or of an entry without tables, because these commands let the user choose the tables.</summary>
    /// <param name="target">What is selected.</param>
    /// <returns>A source, database or schema.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static CommandTarget Whole(CommandTarget target) =>
        target.Item is { Kind: CatalogKind.Database or CatalogKind.Schema } or { Kind: CatalogKind.Folder, Contents: CatalogKind.Table or CatalogKind.View } ? target : target with { Item = null };

    /// <summary>Registers the commands that write files.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="report">Tells which files were written.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static void RegisterExport(AppShell shell, FilesReport report) =>
        shell.Commands.Register(
            new AppCommand(CommandIds.Export, "Export rows…", CommandGroup.Transfer, target => ExportDialog.RunAsync(target, report))
            {
                IsMain = true,
                Order = 1,
                Tip = "Save rows as CSV, Excel, JSON, Parquet, SQL or another format",
                Gesture = new(Key.E, KeyModifiers.Control | KeyModifiers.Shift),
                Applies = static target => ExportDialog.OfferOf(target) is not null,
                Requirement = "Open a query with rows, or select a table first.",
                Places = CommandPlaces.PageMenu | CommandPlaces.RelationMenu,
            },
            new AppCommand("export-tables", "Export several tables…", CommandGroup.Transfer, target => ExportDialog.RunSeveralAsync(Whole(target), report))
            {
                Order = SeveralOrder,
                Tip = "Save tables as files in a folder, as the sheets of a workbook or as one SQL script",
                NeedsSource = true,
                Accepts = static session => session.Catalog is not null,
                Places = CommandPlaces.SourceMenu | CommandPlaces.DatabaseMenu | CommandPlaces.SchemaMenu,
                Roles = StartRoles.Move,
            },
            new AppCommand("show-export", "Show the latest exported files", CommandGroup.Transfer, _ => report.ShowAsync())
            {
                Order = ReportOrder,
                Tip = "Open their folder or copy their paths",
                Applies = _ => report.Latest is not null,
                Requirement = "Nothing was exported yet.",
            });

    /// <summary>Registers the commands that copy rows between sources.</summary>
    /// <param name="shell">Application.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static void RegisterCopy(AppShell shell) => shell.Commands.Register(
        new AppCommand("copy-to", "Copy to…", CommandGroup.Transfer, CopyDialog.RunAsync)
        {
            Order = CopyOrder,
            Tip = "Store the rows in a table of any open source",
            Applies = static target => ExportDialog.OfferOf(target) is not null,
            Requirement = "Open a query with rows, or select a table first.",
            Places = CommandPlaces.PageMenu | CommandPlaces.RelationMenu,
        },
        new AppCommand("copy-tables", "Copy tables to…", CommandGroup.Transfer, static target => CopyTablesDialog.RunAsync(Whole(target)))
        {
            Order = CopyOrder,
            Tip = "Copy several tables or the whole database to another source, with their keys and indexes",
            NeedsSource = true,
            Accepts = static session => session.Catalog is not null,
            Places = CommandPlaces.SourceMenu | CommandPlaces.DatabaseMenu | CommandPlaces.SchemaMenu,
            Roles = StartRoles.Move,
        });

    /// <summary>Registers the commands that read files.</summary>
    /// <param name="shell">Application.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static void RegisterImport(AppShell shell) => shell.Commands.Register(
        new AppCommand(CommandIds.Import, "Import data…", CommandGroup.Transfer, static target => ImportDialog.RunAsync(target, []))
        {
            IsMain = true,
            Tip = "Store files or pasted text in a new or existing table",
            NeedsSource = true,
            Gesture = new(Key.I, KeyModifiers.Control | KeyModifiers.Shift),
            Accepts = static session => session.CanImport,
            Applies = static target => target.Item is not { IsRelation: true } or { Kind: CatalogKind.Table, IsReadOnly: false },
            Requirement = "Rows can only be stored in a table that accepts changes.",
            Places = CommandPlaces.SourceMenu | CommandPlaces.DatabaseMenu | CommandPlaces.SchemaMenu | CommandPlaces.RelationMenu,
            Roles = StartRoles.Move,
        });

    /// <summary>Adds the commands for a whole ReactiveDB database.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="report">Tells which files were written.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static void RegisterFolders(AppShell shell, FilesReport report) => shell.Commands.Register(
        new AppCommand("export-database", "Export database as a folder…", CommandGroup.Transfer, target => DatabaseFolderDialog.ExportAsync(target, report))
        {
            Order = FolderOrder,
            Tip = "Write one text file for each table and the definitions that recreate the database",
            NeedsSource = true,
            Accepts = static session => session is NativeSession,
            Requirement = "Select a ReactiveDB database first.",
            Places = CommandPlaces.SourceMenu,
        },
        new AppCommand("import-database", "Import database folder…", CommandGroup.Transfer, DatabaseFolderDialog.ImportAsync)
        {
            Order = FolderOrder,
            Tip = "Read a folder that an export of a ReactiveDB database wrote",
            Places = CommandPlaces.SourceMenu | CommandPlaces.OpenMenu,
        });

    /// <summary>Adds the comparison.</summary>
    /// <param name="shell">Application.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static void RegisterCompare(AppShell shell) => shell.Commands.Register(
        new AppCommand("compare-data", "Compare data…", CommandGroup.Transfer, DataCompare.RunAsync)
        {
            Order = CompareOrder,
            Tip = "Find and remove the differences between two tables, queries, files, backups or versions",
            Applies = static target => target.Session is not null,
            Requirement = "Open a source first.",
            Places = CommandPlaces.ToolsMenu | CommandPlaces.PageMenu | CommandPlaces.RelationMenu,
        });
}
