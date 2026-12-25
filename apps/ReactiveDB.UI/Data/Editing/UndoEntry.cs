// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>One change made by this application that can be undone while the state before it is kept.</summary>
/// <param name="Description">What was done, in the words of the interface.</param>
/// <param name="Time">When it was done.</param>
/// <param name="Tables">Tables that it could change.</param>
/// <param name="IsUndo">Whether the change was itself an undo, so that undoing it repeats the original change.</param>
/// <param name="Refusal">Why it cannot be undone, or null.</param>
internal sealed record UndoEntry(string Description, DateTimeOffset Time, IReadOnlyList<TableModel> Tables, bool IsUndo, string? Refusal)
{
    /// <summary>Gets the state before the change, or null when it is not kept.</summary>
    internal DatabaseSnapshot? Before { get; init; }

    /// <summary>Gets the state after the change, or null when it is not kept.</summary>
    internal DatabaseSnapshot? After { get; init; }

    /// <summary>Gets the version that the database had after the change.</summary>
    internal long Version { get; init; }

    /// <summary>Gets the text of a command that undoes the change.</summary>
    internal string Title => IsUndo ? $"Repeat: {Description}" : $"Undo: {Description}";

    /// <summary>Reports whether the change could have reached one of some tables.</summary>
    /// <param name="tables">Tables.</param>
    /// <returns>Whether it is possible. It always is when the tables of the change are not known.</returns>
    internal bool Touches(IReadOnlyList<TableModel> tables)
    {
        foreach (var table in tables)
        {
            foreach (var changed in Tables)
            {
                if (IsSame(changed.Item, table.Item))
                {
                    return true;
                }
            }
        }

        return Tables.Count == 0;
    }

    /// <summary>Compares two tables. One of them can lack its schema.</summary>
    /// <param name="left">First table.</param>
    /// <param name="right">Second table.</param>
    /// <returns>Whether both can be the same table.</returns>
    private static bool IsSame(CatalogItem left, CatalogItem right) =>
        left.Name.Equals(right.Name, StringComparison.OrdinalIgnoreCase) && (left.Schema is null || right.Schema is null || left.Schema.Equals(right.Schema, StringComparison.OrdinalIgnoreCase));
}
