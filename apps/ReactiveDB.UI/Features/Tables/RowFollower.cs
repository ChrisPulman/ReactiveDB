// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Threading;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Results;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.State.Tables;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Features.Tables;

/// <summary>
/// Keeps the selection at the rows that the user chose when a refresh, a save, an undo or other conditions put other rows in their places. Rows are recognized by their key.
/// Nothing is read to find a row. When the place of the row is not in memory, the key is compared as soon as it is, and nothing can be changed before.
/// A row that is not found leaves nothing selected, so that the next key cannot change its neighbor.
/// </summary>
/// <param name="grid">Grid.</param>
/// <param name="move">Tells the inputs of the current row about its earlier and its present place.</param>
/// <param name="leave">Writes the text that is being typed into its row, because the row is not shown any more.</param>
/// <param name="report">Shows a message.</param>
internal sealed class RowFollower(ResultGrid grid, Action<int, int> move, Action leave, Action<string> report)
{
    /// <summary>Largest number of selected rows that are recognized one by one.</summary>
    internal const int MaximumRows = 2 * PageSet.PageRows;

    /// <summary>Tells that somebody deleted the row.</summary>
    internal const string Deleted = "The selected row was deleted, so nothing is selected.";

    /// <summary>Tells that a new row was taken back.</summary>
    internal const string Removed = "The new row was removed, so nothing is selected.";

    /// <summary>Tells that the row is not at its place any more, although the same rows were asked for.</summary>
    internal const string Missing = "The selected row was deleted, changed or moved, so nothing is selected.";

    /// <summary>Tells that the row does not meet the conditions, or comes later.</summary>
    internal const string Unmet = "The selected row is not among the rows that are shown now, so nothing is selected.";

    /// <summary>Tells that a selection of several rows became smaller.</summary>
    internal const string Reduced = "Other rows are shown now, so only the current row is still selected.";

    /// <summary>Tells that a selection of rows that were not read is gone.</summary>
    internal const string Replaced = "Other rows are shown now, so nothing is selected.";

    /// <summary>Tells what happened to a change of the row.</summary>
    internal const string Kept = " Your change to it is kept.";

    /// <summary>Version of rows that nobody has seen.</summary>
    private const int Unknown = -1;

    /// <summary>Rows in which the selection is.</summary>
    private TableRows? _rows;

    /// <summary>Query of these rows.</summary>
    private TableQuery? _query;

    /// <summary>Selected cells.</summary>
    private GridRange _range;

    /// <summary>Number of selections in the grid, which changes when the user selects something else.</summary>
    private int _selections;

    /// <summary>Number of stored rows above the new ones.</summary>
    private int _stored;

    /// <summary>Version of the rows in which the keys were read. It changes when all rows are replaced.</summary>
    private int _version;

    /// <summary>Latest version in which the current row was looked for.</summary>
    private int _searched;

    /// <summary>Key of the current row, or null for one that is not known.</summary>
    private RowKey? _key;

    /// <summary>Unsaved state of the current row, or null.</summary>
    private RowEdit? _edit;

    /// <summary>Key of the row where the selection began.</summary>
    private RowKey? _anchor;

    /// <summary>Keys of several selected rows from the top, or null when there is only one or too many of them.</summary>
    private RowKey?[]? _keys;

    /// <summary>Number of times that the changes were stored. It also tells about a save that was over before anybody looked.</summary>
    private int _saves;

    /// <summary>Gets a value indicating whether a row that cannot be recognized keeps its place. Otherwise nothing is selected after a refresh.</summary>
    internal bool KeepsPlace { get; init; } = true;

    /// <summary>Gets a value indicating whether the selection is being moved to the new place of its row.</summary>
    internal bool IsMoving { get; private set; }

    /// <summary>Gets a value indicating whether the user chose the current row. Otherwise the first of the rows that are on their way takes its place.</summary>
    internal bool IsChosen { get; private set; } = true;

    /// <summary>Gets a value indicating whether so many rows are selected that they are not recognized after a refresh.</summary>
    internal bool HasManyRows => !grid.IsReleased && grid.Range.Bottom - grid.Range.Top >= MaximumRows;

    /// <summary>Gets a value indicating whether the current row is a new one.</summary>
    private bool IsNew => _range.Row >= _stored;

    /// <summary>Shows rows that arrived on the interface thread, so that none of them takes the place of another one while a key or a click is handled.</summary>
    /// <param name="change">Shows the rows.</param>
    /// <returns>Completion of the change.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task ApplyAsync(Action change) => Dispatcher.UIThread.InvokeAsync(change).GetTask();

    /// <summary>Remembers that the user chose the current row, also when it was selected before.</summary>
    internal void Choose() => IsChosen = true;

    /// <summary>Selects whichever row takes the place of the current one, because other rows were asked for and the user has chosen none of them.</summary>
    /// <param name="rows">Rows.</param>
    internal void Restart(TableRows rows)
    {
        Remember(rows);
        IsChosen = false;
    }

    /// <summary>Tells which row has to be at the selected place. When the place is not in memory, its row is compared as soon as it was read.</summary>
    /// <param name="rows">Rows.</param>
    /// <param name="key">Key of the row.</param>
    internal void Expect(TableRows rows, RowKey key)
    {
        if (rows.KeyAt(_range.Row) is null)
        {
            (_key, _version) = (key, Unknown);
        }
    }

    /// <summary>Reports whether nobody knows which row is at the selected place, because the place is not in memory. A server can have another row there when it is read again.</summary>
    /// <param name="rows">Rows.</param>
    /// <param name="isChange">Whether the rows are to be changed. Rows that are only copied need no comparison, unless all of them were replaced since they were seen.</param>
    /// <returns>Whether nothing can be done before the current row, and the one where the selection began, were read again.</returns>
    internal bool IsAway(TableRows rows, bool isChange)
    {
        return isChange
            ? IsUnread(_key, _range.Row) || IsUnread(_anchor, _range.AnchorRow)
            : _version != rows.Pages.Version && IsUnread(_key, _range.Row);

        bool IsUnread(RowKey? known, int row) => known is not null && rows.KeyAt(row) is null;
    }

    /// <summary>Compares a row that was read from the selected place with the one that the user chose.</summary>
    /// <param name="present">Key of the row that was read, or null for one that has none.</param>
    /// <returns>Whether it is certainly another row.</returns>
    internal bool IsOther(RowKey? present) => _key is { } key && present is { } other && !key.Equals(other);

    /// <summary>Moves the selection with its rows, or selects nothing when the current row is not there any more.</summary>
    /// <param name="rows">Rows.</param>
    /// <param name="isUsed">Whether the user is typing or choosing a value of the current row.</param>
    internal void Follow(TableRows rows, bool isUsed)
    {
        var isSame = !grid.IsReleased && ReferenceEquals(rows, _rows) && grid.Selections == _selections;
        if (rows.IsSaving)
        {
            // Until the changes are forgotten, a stored row is also still a new one. The user can go on to another row meanwhile.
            FollowSaving(rows, isSame);
            return;
        }

        IsChosen |= isUsed;
        if (isSame && IsChosen)
        {
            FollowChosen(rows, _saves != rows.Saves && !rows.HasChanges);
            return;
        }

        IsChosen = !isSame || !rows.Pages.IsReplacing;
        Remember(rows);
    }

    /// <summary>Remembers another row that the user chose while the changes are being stored, or the change of the same one as it is stored.</summary>
    /// <param name="rows">Rows.</param>
    /// <param name="isSame">Whether the same row is selected.</param>
    private void FollowSaving(TableRows rows, bool isSame)
    {
        if (!isSame)
        {
            Choose();
            Remember(rows);
        }
        else if (_edit is { Original: not null } edit && rows.HasChanges && rows.Edits!.Edit(edit.Key) is null)
        {
            // The user gave the change up, so the row keeps its key.
            _edit = null;
        }
    }

    /// <summary>Moves the selection with the row that the user chose, or selects nothing.</summary>
    /// <param name="rows">Rows.</param>
    /// <param name="isStored">Whether the changes were just stored.</param>
    private void FollowChosen(TableRows rows, bool isStored)
    {
        if (_key is not { } key)
        {
            FollowUnknown(rows, isStored);
            return;
        }

        var version = rows.Pages.Version;
        var isWaiting = IsWaiting(rows, isStored);
        if (isWaiting && _searched == version)
        {
            return;
        }

        _searched = version;
        var row = Find(rows, key, isStored);
        if (row >= 0)
        {
            MoveTo(rows, row, isStored);
            Remember(rows);
        }
        else if (!isWaiting)
        {
            Lose(rows, isStored ? null : Explain(rows));
        }
    }

    /// <summary>Determines whether the key of the current row is compared later, when its place is in memory.</summary>
    /// <param name="rows">Rows.</param>
    /// <param name="isStored">Whether the changes were just stored.</param>
    /// <returns>Whether the row can still be at its place. In the rows of another query, the place has no meaning.</returns>
    private bool IsWaiting(TableRows rows, bool isStored) =>
        rows.KeyAt(_range.Row) is null
        && !IsNew
        && _range.Row < rows.Pages.Count
        && ReferenceEquals(_query, rows.Pages.ShownQuery)
        && !(isStored && _edit is { IsDeleted: true });

    /// <summary>Explains why the current row is not selected any more.</summary>
    /// <param name="rows">Rows.</param>
    /// <returns>The message.</returns>
    private string Explain(TableRows rows)
    {
        if (IsNew)
        {
            return Removed;
        }

        var missing = ReferenceEquals(_query, rows.Pages.ShownQuery) ? Missing : Unmet;
        return rows.IsComplete ? Deleted : missing;
    }

    /// <summary>Keeps the place of a row that was never read, or of a table whose rows cannot be told apart. Several rows that were not read are not selected again.</summary>
    /// <param name="rows">Rows.</param>
    /// <param name="isStored">Whether the changes were just stored.</param>
    private void FollowUnknown(TableRows rows, bool isStored)
    {
        var isSafe = KeepsPlace && (!rows.HasKey || _range.Top == _range.Bottom);
        if (!isSafe && _version != rows.Pages.Version)
        {
            Lose(rows, isStored ? null : Replaced);
            return;
        }

        Remember(rows);
    }

    /// <summary>Finds the current row among those in memory.</summary>
    /// <param name="rows">Rows.</param>
    /// <param name="key">Key of the row.</param>
    /// <param name="isStored">Whether the changes were just stored.</param>
    /// <returns>Its present place, or minus one when it is not in memory.</returns>
    private int Find(TableRows rows, RowKey key, bool isStored)
    {
        if (IsNew && !isStored)
        {
            return rows.Edits?.Find(key, rows.Pages.Count + _range.Row - _stored) ?? -1;
        }

        // The user can have changed the key.
        var found = isStored && _edit is { } edit ? rows.FindStored(edit, _range.Row) : -1;
        return found >= 0 || IsNew ? found : rows.Find(key, _range.Row);
    }

    /// <summary>Selects the same rows at their present places. When they are not together any more, only the current one stays selected.</summary>
    /// <param name="rows">Rows.</param>
    /// <param name="row">Present place of the current row.</param>
    /// <param name="isStored">Whether the changes were just stored.</param>
    private void MoveTo(TableRows rows, int row, bool isStored)
    {
        var distance = row - _range.Row;
        var isWhole = _range.Top == _range.Bottom || IsWhole(rows, distance, isStored);
        var range = grid.Range with { AnchorRow = isWhole ? _range.AnchorRow + distance : row, Row = row };
        if (distance == 0 && range == grid.Range)
        {
            return;
        }

        IsMoving = true;
        try
        {
            move(_range.Row, row);
            grid.Follow(range);
        }
        finally
        {
            IsMoving = false;
        }

        if (!isWhole && !isStored)
        {
            report(Reduced);
        }
    }

    /// <summary>Checks whether all selected rows moved together and no other one is between them.</summary>
    /// <param name="rows">Rows.</param>
    /// <param name="distance">Number of rows by which the current one moved.</param>
    /// <param name="isStored">Whether the changes were just stored.</param>
    /// <returns>Whether the same rows can stay selected.</returns>
    private bool IsWhole(TableRows rows, int distance, bool isStored)
    {
        bool? isAnchor = _anchor is { } anchor && rows.KeyAt(_range.AnchorRow + distance) is { } present ? anchor.Equals(present) : null;
        if (_range.Top >= _stored)
        {
            // New rows are only added at the end. When the first and the last one moved together, all between them did.
            return !isStored && isAnchor is true;
        }

        var isUntouched = distance == 0 && isAnchor is not false && _range.Bottom < _stored && _version == rows.Pages.Version;
        return isUntouched || HasSameKeys(rows, distance);
    }

    /// <summary>Compares the selected rows with the present ones.</summary>
    /// <param name="rows">Rows.</param>
    /// <param name="distance">Number of rows by which the current one moved.</param>
    /// <returns>Whether every row is known, and moved by the same distance.</returns>
    private bool HasSameKeys(TableRows rows, int distance)
    {
        for (var index = 0; index < _keys?.Length; index++)
        {
            if (_keys[index] is not { } key || rows.KeyAt(_range.Top + index + distance) is not { } present || !key.Equals(present))
            {
                return false;
            }
        }

        return _keys is not null;
    }

    /// <summary>Selects nothing, because the current row is not in memory.</summary>
    /// <param name="rows">Rows.</param>
    /// <param name="explanation">What happened, or null after a save, which has a message of its own.</param>
    private void Lose(TableRows rows, string? explanation)
    {
        var key = _key;
        var isOther = !ReferenceEquals(_query, rows.Pages.ShownQuery);
        IsMoving = true;
        try
        {
            leave();
            grid.Release();
        }
        finally
        {
            IsMoving = false;
        }

        if (isOther)
        {
            // Nothing keeps the view in the middle of rows that the user has not seen.
            grid.Offset = grid.Offset.WithY(0);
        }

        Remember(rows);
        if (explanation is not null)
        {
            report(key is { } lost && rows.Edits?.Edit(lost) is not null ? explanation + Kept : explanation);
        }
    }

    /// <summary>Remembers the selected rows by their keys.</summary>
    /// <param name="rows">Rows.</param>
    private void Remember(TableRows rows)
    {
        var pages = rows.Pages;

        // A row that left the memory is still the one that was seen at its place.
        var isSame = ReferenceEquals(rows, _rows) && _version == pages.Version;
        var known = isSame && _range.Row == grid.Range.Row ? _key : null;
        var first = isSame && _range.AnchorRow == grid.Range.AnchorRow ? _anchor : null;
        (_rows, _query, _version, _searched, _saves) = (rows, pages.ShownQuery, pages.Version, pages.Version, rows.Saves);
        (_stored, _range, _selections) = (pages.Count, grid.Range, grid.Selections);
        (_key, _edit, _anchor, _keys) = grid.IsReleased
            ? default
            : (rows.KeyAt(_range.Row) ?? known, rows.Edits?.Edit(_range.Row), rows.KeyAt(_range.AnchorRow) ?? first, KeysOf(rows));
    }

    /// <summary>Reads the keys of several selected rows.</summary>
    /// <param name="rows">Rows.</param>
    /// <returns>The keys from the top, or null when there is only one row or too many.</returns>
    private RowKey?[]? KeysOf(TableRows rows)
    {
        var count = _range.Bottom + 1 - _range.Top;
        if (count is 1 or > MaximumRows)
        {
            return null;
        }

        var keys = new RowKey?[count];
        for (var index = 0; index < count; index++)
        {
            keys[index] = rows.KeyAt(_range.Top + index);
        }

        return keys;
    }
}
