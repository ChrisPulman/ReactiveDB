// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Features.Tables;

/// <summary>Identifiers of the commands for the rows of a table.</summary>
internal static class TableCommandIds
{
    /// <summary>Reads the rows again.</summary>
    internal const string Refresh = "rows-refresh";

    /// <summary>Reads the rows again whenever the database changes.</summary>
    internal const string Automatic = "rows-automatic";

    /// <summary>Adds a condition.</summary>
    internal const string Filter = "rows-filter";

    /// <summary>Shows only rows with the current value.</summary>
    internal const string FilterValue = "rows-filter-value";

    /// <summary>Hides rows with the current value.</summary>
    internal const string ExcludeValue = "rows-exclude-value";

    /// <summary>Searches every column.</summary>
    internal const string Find = "rows-find";

    /// <summary>Orders the rows by the current column, smallest value first.</summary>
    internal const string SortAscending = "rows-sort-ascending";

    /// <summary>Orders the rows by the current column, largest value first.</summary>
    internal const string SortDescending = "rows-sort-descending";

    /// <summary>Removes every condition, the search and the order.</summary>
    internal const string ShowAll = "rows-show-all";

    /// <summary>Chooses, orders and freezes the columns.</summary>
    internal const string Columns = "rows-columns";

    /// <summary>Shows the current row as a form.</summary>
    internal const string Form = "rows-form";

    /// <summary>Opens the query of the rows in an editor.</summary>
    internal const string ShowSql = "rows-sql";

    /// <summary>Opens the current value in a larger window.</summary>
    internal const string OpenValue = "rows-open-value";

    /// <summary>Opens the row to which the current one refers.</summary>
    internal const string Referenced = "rows-referenced";

    /// <summary>Lists the rows that refer to the current one.</summary>
    internal const string Referring = "rows-referring";

    /// <summary>Adds a row.</summary>
    internal const string Add = "rows-add";

    /// <summary>Copies the current row into a new one.</summary>
    internal const string Duplicate = "rows-duplicate";

    /// <summary>Deletes the selected rows.</summary>
    internal const string Delete = "rows-delete";

    /// <summary>Removes the selected values.</summary>
    internal const string SetNull = "rows-null";

    /// <summary>Gives the selected cells their defaults.</summary>
    internal const string SetDefault = "rows-default";

    /// <summary>Copies the first selected row downwards.</summary>
    internal const string FillDown = "rows-fill";

    /// <summary>Writes the clipboard into cells.</summary>
    internal const string Paste = "rows-paste";

    /// <summary>Discards the changes of the selected rows.</summary>
    internal const string Revert = "rows-revert";

    /// <summary>Takes the last edit back.</summary>
    internal const string Undo = "rows-undo";

    /// <summary>Repeats an edit.</summary>
    internal const string Redo = "rows-redo";

    /// <summary>Stores the changes.</summary>
    internal const string Save = "rows-save";

    /// <summary>Discards the changes.</summary>
    internal const string Discard = "rows-discard";

    /// <summary>Shows the statements that store the changes.</summary>
    internal const string Preview = "rows-preview";

    /// <summary>Takes a saved change back.</summary>
    internal const string UndoSaved = "undo-change";

    /// <summary>Lists the saved changes.</summary>
    internal const string History = "undo-history";
}
