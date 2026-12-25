// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Features.Tables;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Tables;

namespace ReactiveDB.UI.Features;

/// <summary>Shows and edits the rows of tables and views, and takes saved changes back.</summary>
internal static class TableDataFeature
{
    /// <summary>Position of the rows among the sections of a table.</summary>
    private const int SectionOrder = 10;

    /// <summary>Position of the commands that change rows.</summary>
    private const int EditOrder = 20;

    /// <summary>Position of the commands that store changes.</summary>
    private const int SaveOrder = 40;

    /// <summary>Position of the commands for saved changes.</summary>
    private const int HistoryOrder = 60;

    /// <summary>Name of the command that follows the database.</summary>
    private const string AutomaticName = "Refresh rows automatically";

    /// <summary>Requirement of the commands that show rows.</summary>
    private const string NeedsRows = "Open the rows of a table first.";

    /// <summary>Requirement of the commands that change rows.</summary>
    private const string NeedsEditing = "Open the rows of a table that can be edited first.";

    /// <summary>Requirement of the commands that use the current cell.</summary>
    private const string NeedsCell = "Select a row of a table first.";

    /// <summary>Requirement of the commands that change the current row.</summary>
    private const string NeedsEditableRow = "Select a row of a table that can be edited first.";

    /// <summary>Requirement of the commands for unsaved changes.</summary>
    private const string NeedsChanges = "Change a row first.";

    /// <summary>Registers the section and its commands.</summary>
    /// <param name="shell">Application.</param>
    internal static void Register(AppShell shell)
    {
        var memory = new ArrangementMemory();
        shell.TableSections.Add(new(SectionIds.Data, "Data", SectionOrder, static target => target.Relation is not null, context => DataSection.Create(context, memory)));
        shell.Commands.Register([.. ViewCommands(), .. EditCommands(), .. ChangeCommands(), .. HistoryCommands()]);
        shell.Commands.AddShortcuts(TableKeys.List(shell.Commands));
    }

    /// <summary>Gets the rows that are visible.</summary>
    /// <param name="target">Target of a command.</param>
    /// <returns>The section, or null.</returns>
    private static DataSection? SectionOf(CommandTarget target) => (target.Page as SectionPage)?.Current as DataSection;

    /// <summary>Creates a command for the visible rows.</summary>
    /// <param name="id">Identifier.</param>
    /// <param name="title">Name.</param>
    /// <param name="tip">Explanation.</param>
    /// <param name="run">Action.</param>
    /// <returns>The command.</returns>
    private static AppCommand Create(string id, string title, string tip, Func<DataSection, Task> run) =>
        new(id, title, CommandGroup.Rows, target => SectionOf(target) is { } section ? run(section) : Task.CompletedTask)
        {
            Tip = tip,
            Applies = static target => SectionOf(target) is { Rows: not null },
            Requirement = NeedsRows,
        };

    /// <summary>Creates a command for the visible rows.</summary>
    /// <param name="id">Identifier.</param>
    /// <param name="title">Name.</param>
    /// <param name="tip">Explanation.</param>
    /// <param name="run">Action.</param>
    /// <returns>The command.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static AppCommand Create(string id, string title, string tip, Action<DataSection> run) => Create(id, title, tip, section =>
    {
        run(section);
        return Task.CompletedTask;
    });

    /// <summary>Creates the commands that change what is shown.</summary>
    /// <returns>The commands.</returns>
    private static AppCommand[] ViewCommands() =>
    [
        Create(TableCommandIds.Refresh, "Refresh rows", "Read the rows again and keep the position", static section => section.RefreshAsync()),
        Create(TableCommandIds.Automatic, AutomaticName, "Read the rows again whenever the database changes", static section => section.RefreshAutomatically(!section.RefreshesAutomatically)) with
        {
            TitleFor = static target => SectionOf(target) is { RefreshesAutomatically: true } ? "Stop refreshing rows automatically" : AutomaticName,
            Applies = static target => SectionOf(target) is { Rows: not null, Session.Changes: not null },
        },
        Create(TableCommandIds.Filter, "Add filter", "Show only rows that meet a condition", static section => section.AddFilter()),
        Create(TableCommandIds.FilterValue, "Filter by this value", "Show only rows with the current value", static section => section.FilterByValue(FilterOperator.Equal)) with
        {
            Applies = static target => SectionOf(target) is { HasCell: true },
            Requirement = NeedsCell,
        },
        Create(TableCommandIds.ExcludeValue, "Exclude this value", "Hide the rows with the current value", static section => section.FilterByValue(FilterOperator.NotEqual)) with
        {
            Applies = static target => SectionOf(target) is { HasCell: true },
            Requirement = NeedsCell,
        },
        Create(TableCommandIds.Find, "Find in all columns", "Show only rows that contain a text in any column", static section => section.FocusFind()),
        CreateSort(TableCommandIds.SortAscending, "ascending", "smallest", false),
        CreateSort(TableCommandIds.SortDescending, "descending", "largest", true),
        Create(TableCommandIds.ShowAll, "Show all rows", "Remove the filters, the search and the order", static section => section.ShowAll()) with
        {
            Applies = static target => SectionOf(target) is { Rows: not null, IsArranged: true },
        },
        Create(TableCommandIds.Columns, "Choose columns…", "Choose the visible columns, their order and the ones that stay at the left", static section => section.ChooseColumnsAsync()),
        Create(TableCommandIds.Form, "Show row as a form", "Show the current row with all of its columns and related rows", static section => section.ToggleForm(!section.ShowsForm)) with
        {
            TitleFor = static target => SectionOf(target) is { ShowsForm: true } ? "Close the form" : "Show row as a form",
        },
        Create(TableCommandIds.ShowSql, "Show SQL of these rows", "Open the query of these rows in an editor", static section => section.ShowSql()),
        Create(TableCommandIds.OpenValue, "Open value…", "Show the complete value, load it from a file or save it to one", static section => section.OpenValueAsync()) with
        {
            Applies = static target => SectionOf(target) is { HasCell: true },
            Requirement = NeedsCell,
        },
        Create(TableCommandIds.Referenced, "Go to referenced row", "Open the row of another table to which this row refers", static section => section.Follow(section.Outgoing()[0])) with
        {
            TitleFor = static target => SectionOf(target)?.Outgoing() is [var link, ..] ? link.Title : "Go to referenced row",
            Applies = static target => SectionOf(target)?.Outgoing().Count > 0,
            Requirement = "Select a row that refers to another table first.",
        },
        Create(TableCommandIds.Referring, "Rows that refer to this row", "Open the rows of another table that refer to this row", static section => section.Follow(section.Incoming()[0])) with
        {
            TitleFor = static target => SectionOf(target)?.Incoming() is [var link, ..] ? link.Title : "Rows that refer to this row",
            Applies = static target => SectionOf(target)?.Incoming().Count > 0,
            Requirement = "Select a row to which other tables refer first.",
        },
    ];

    /// <summary>Creates a command that orders the rows by the current column.</summary>
    /// <param name="id">Identifier.</param>
    /// <param name="order">Name of the order.</param>
    /// <param name="first">Name of the value that comes first.</param>
    /// <param name="descending">Whether the largest value comes first.</param>
    /// <returns>The command, which needs a current cell.</returns>
    private static AppCommand CreateSort(string id, string order, string first, bool descending) =>
        Create(id, $"Sort by this column, {order}", $"Order the rows by the current column, the {first} value first", section => section.Sort(section.CurrentColumn, descending, false)) with
        {
            Applies = static target => SectionOf(target) is { HasCell: true },
            Requirement = NeedsCell,
        };

    /// <summary>Creates a command that changes rows.</summary>
    /// <param name="id">Identifier.</param>
    /// <param name="title">Name.</param>
    /// <param name="tip">Explanation.</param>
    /// <param name="run">Action.</param>
    /// <returns>The command, which needs a current cell.</returns>
    private static AppCommand CreateEdit(string id, string title, string tip, Func<RowActions, Task> run) => Create(id, title, tip, section => section.ChangeAsync(run)) with
    {
        Order = EditOrder,
        Requirement = NeedsEditableRow,
        Applies = static target => SectionOf(target) is { CanEdit: true, HasCell: true },
    };

    /// <summary>Creates a command for the changes that are not saved.</summary>
    /// <param name="id">Identifier.</param>
    /// <param name="title">Name.</param>
    /// <param name="tip">Explanation.</param>
    /// <param name="run">Action.</param>
    /// <returns>The command, which needs a change.</returns>
    private static AppCommand CreateChange(string id, string title, string tip, Func<DataSection, Task> run) => Create(id, title, tip, run) with
    {
        Order = SaveOrder,
        Requirement = NeedsChanges,
        Applies = static target => SectionOf(target) is { CanEdit: true, HasChanges: true },
    };

    /// <summary>Creates the commands that change rows.</summary>
    /// <returns>The commands.</returns>
    private static AppCommand[] EditCommands() =>
    [
        Create(TableCommandIds.Add, "Add row", "Add a row at the end", static section => section.AddRow()) with { Order = EditOrder, Requirement = NeedsEditing, Applies = CanEdit },
        CreateEdit(TableCommandIds.Duplicate, "Duplicate row", "Copy the current row to the end", static actions => actions.DuplicateAsync()),
        CreateEdit(TableCommandIds.Delete, "Delete rows", "Delete the selected rows when you save", static actions => actions.DeleteAsync()),
        CreateEdit(TableCommandIds.SetNull, "Set to null", "Remove the selected values", static actions => actions.SetAsync(null)),
        CreateEdit(TableCommandIds.SetDefault, "Set to default", "Let the database fill the selected cells", static actions => actions.SetAsync(DefaultValue.Instance)),
        CreateEdit(TableCommandIds.FillDown, "Fill down", "Copy the first selected row into the rows below it", static actions => actions.FillDownAsync()),
        CreateEdit(TableCommandIds.Paste, "Paste cells", "Write copied cells from a spreadsheet, starting at the current cell", static actions => actions.PasteAsync()) with
        {
            Requirement = NeedsEditing,
            Applies = CanEdit,
        },
        CreateEdit(TableCommandIds.Revert, "Discard changes of these rows", "Return the selected rows to their stored values", static actions => actions.RevertAsync()) with
        {
            Applies = static target => SectionOf(target) is { CanEdit: true, HasChanges: true, HasCell: true },
        },
    ];

    /// <summary>Creates the commands for the changes that are not saved.</summary>
    /// <returns>The commands.</returns>
    private static AppCommand[] ChangeCommands() =>
    [
        CreateChange(TableCommandIds.Save, "Save changes", "Store every change in one transaction", static section => section.SaveAsync()) with
        {
            TitleFor = static target => SectionOf(target) is { HasChanges: true, Saver: { } saver } ? $"Save {saver.Changes}" : "Save changes",
            Applies = static target => SectionOf(target) is { CanEdit: true, CanSave: true },
        },
        CreateChange(TableCommandIds.Discard, "Discard changes", "Drop every change that is not saved", static section => section.Saver!.DiscardAsync()),
        CreateChange(TableCommandIds.Preview, "Preview SQL of changes", "Show the statements that store the changes", static section => section.Saver!.PreviewAsync()),
        Create(TableCommandIds.Undo, "Undo edit", "Take the last edit back", static section => section.Undo()) with
        {
            Order = SaveOrder,
            Requirement = NeedsChanges,
            Applies = static target => SectionOf(target) is { CanEdit: true, Rows: { IsChanging: true } or { Edits.CanUndo: true } },
        },
        Create(TableCommandIds.Redo, "Redo edit", "Repeat the edit that was taken back", static section => section.Actions!.Redo()) with
        {
            Order = SaveOrder,
            Requirement = NeedsChanges,
            Applies = static target => SectionOf(target) is { CanEdit: true, Rows.Edits.CanRedo: true },
        },
    ];

    /// <summary>Creates the commands for saved changes.</summary>
    /// <returns>The commands.</returns>
    private static AppCommand[] HistoryCommands() =>
    [
        new(TableCommandIds.UndoSaved, "Undo last saved change", CommandGroup.Rows, UndoHistory.UndoLatestAsync)
        {
            Order = HistoryOrder,
            Tip = "Return the rows of the last saved change to their earlier values",
            TitleFor = static target => UndoHistory.Latest(target)?.Title ?? "Undo last saved change",
            NeedsSource = true,
            Accepts = static session => session is NativeSession,
            Requirement = UndoHistory.Nothing,
            Applies = static target => UndoHistory.Latest(target) is not null,
            Places = CommandPlaces.SourceMenu,
        },
        new(TableCommandIds.History, "Undo history…", CommandGroup.Rows, UndoHistory.ShowAsync)
        {
            Order = HistoryOrder + 1,
            Tip = "List the saved changes and take any of them back",
            NeedsSource = true,
            Accepts = static session => session is NativeSession,
            Places = CommandPlaces.SourceMenu,
        },
    ];

    /// <summary>Reports whether rows can be changed now.</summary>
    /// <param name="target">Target of a command.</param>
    /// <returns>Whether they can.</returns>
    private static bool CanEdit(CommandTarget target) => SectionOf(target) is { CanEdit: true };
}
