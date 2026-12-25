// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Tables;

/// <summary>A row that was changed at two places.</summary>
/// <param name="Title">Table and key of the row.</param>
/// <param name="Explanation">What happened to it.</param>
/// <param name="Fields">Key columns and the columns that differ.</param>
internal sealed record ConflictItem(string Title, string Explanation, IReadOnlyList<ConflictField> Fields)
{
    /// <summary>Text of a value that only the other change touched, so that it stays as it is now.</summary>
    internal const string Unchanged = "(not changed)";

    /// <summary>Text of a row that does not exist.</summary>
    private const string Missing = "(no row)";

    /// <summary>Text of a value that the source assigns to a new row.</summary>
    private const string Assigned = "(default)";

    /// <summary>Text of a missing value.</summary>
    private const string Empty = "null";

    /// <summary>Gets the choice that stores the change, or null when the usual words describe it.</summary>
    internal string? KeepMine { get; init; }

    /// <summary>Gets the choice that drops the change, or null when the usual words describe it.</summary>
    internal string? KeepCurrent { get; init; }

    /// <summary>Compares the versions of a row.</summary>
    /// <param name="table">Table.</param>
    /// <param name="change">Change that is not stored.</param>
    /// <param name="current">Stored values, or null when the row no longer exists.</param>
    /// <returns>The texts to display.</returns>
    internal static ConflictItem Create(TableModel table, RowChange change, object?[]? current)
    {
        var fields = new List<ConflictField>();
        var keys = new List<string>();
        for (var column = 0; column < RowIdentity.VisibleColumns(table); column++)
        {
            var name = table.Columns[column].Name;
            var field = Compare(change, current, name, column);
            var isKey = NameList.Contains(table.RowKey, name);
            if (isKey)
            {
                keys.Add($"{name} {(change.Original is null ? field.Mine : field.Original)}");
            }

            if (isKey || field.Mine != field.Original || field.Current != field.Original)
            {
                fields.Add(field);
            }
        }

        return new($"{table.Item.Name}, {string.Join(", ", keys)}", Explain(change.Kind, current is not null), fields);
    }

    /// <summary>Tells what happened to a row.</summary>
    /// <param name="kind">Change that is not stored.</param>
    /// <param name="exists">Whether the row is still stored.</param>
    /// <returns>The sentence.</returns>
    private static string Explain(RowChangeKind kind, bool exists) => (kind, exists) switch
    {
        (_, false) => "Somebody deleted this row meanwhile.",
        (RowChangeKind.Delete, _) => "You delete this row, but somebody changed it meanwhile.",
        (RowChangeKind.Insert, _) => "A row with the same key exists already.",
        _ => "Somebody changed this row meanwhile.",
    };

    /// <summary>Compares the versions of a value.</summary>
    /// <param name="change">Change that is not stored.</param>
    /// <param name="current">Stored values, or null when the row no longer exists.</param>
    /// <param name="name">Column name.</param>
    /// <param name="column">Column position.</param>
    /// <returns>The texts to display.</returns>
    private static ConflictField Compare(RowChange change, object?[]? current, string name, int column)
    {
        var original = Text(change.Original, column);
        var stored = Text(current, column);

        // A change of a stored row writes only its own values. A removed row is added again with all of them.
        var isMine = current is null || change.Kind is not RowChangeKind.Update || change.Values.ContainsKey(name);
        var mine = TextOf(change, name) ?? (isMine || stored == original ? original : Unchanged);
        return new(name, original, mine, stored) { IsDisputed = isMine && mine != stored };
    }

    /// <summary>Gets the text of a value that the user entered.</summary>
    /// <param name="change">Change that is not stored.</param>
    /// <param name="column">Column name.</param>
    /// <returns>The new text, or null when the user did not enter a value.</returns>
    private static string? TextOf(RowChange change, string column) => change.Kind switch
    {
        RowChangeKind.Delete => Missing,
        _ when change.Values.TryGetValue(column, out var value) => Text(value),
        RowChangeKind.Insert => Assigned,
        _ => null,
    };

    /// <summary>Gets the text of a stored value.</summary>
    /// <param name="row">Row, or null when it does not exist.</param>
    /// <param name="column">Column.</param>
    /// <returns>The text.</returns>
    private static string Text(object?[]? row, int column) => row is null || column >= row.Length ? Missing : Text(row[column]);

    /// <summary>Gets the text of a value.</summary>
    /// <param name="value">Value.</param>
    /// <returns>The text, which also names a missing value.</returns>
    private static string Text(object? value) => value is null ? Empty : CellText.Preview(value);
}
