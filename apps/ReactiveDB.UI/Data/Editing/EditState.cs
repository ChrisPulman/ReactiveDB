// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>All unsaved rows at one moment. Undo returns to an earlier instance.</summary>
/// <param name="Stored">Changed and deleted rows by key.</param>
/// <param name="Added">New rows in the order in which they are shown after the stored ones.</param>
internal sealed record EditState(ImmutableDictionary<RowKey, RowEdit> Stored, ImmutableList<RowEdit> Added)
{
    /// <summary>Gets the state without changes.</summary>
    internal static EditState Empty { get; } = new(ImmutableDictionary<RowKey, RowEdit>.Empty, []);

    /// <summary>Gets a value indicating whether there is nothing to save.</summary>
    internal bool IsEmpty => Stored.IsEmpty && Added.TrueForAll(static edit => edit.IsBlank);

    /// <summary>Counts the changes.</summary>
    /// <returns>The numbers.</returns>
    internal EditSummary Summarize()
    {
        var deleted = 0;
        var invalid = 0;
        var edits = Edits();
        foreach (var edit in edits)
        {
            deleted += edit.IsDeleted ? 1 : 0;
            invalid += edit.IsInvalid ? 1 : 0;
        }

        return new(edits.Length - Stored.Count, Stored.Count - deleted, deleted, invalid);
    }

    /// <summary>Lists the rows in the order in which they are saved, which is stable for the same state.</summary>
    /// <returns>Stored rows by position, then new rows. Rows that were only offered are left out.</returns>
    internal RowEdit[] Edits()
    {
        var added = Added.FindAll(static edit => !edit.IsBlank);
        var edits = new RowEdit[Stored.Count + added.Count];
        var index = 0;
        foreach (var edit in Stored.Values)
        {
            edits[index] = edit;
            index++;
        }

        Array.Sort(edits, 0, index, Comparer<RowEdit>.Create(static (left, right) => left.Index.CompareTo(right.Index)));
        added.CopyTo(edits, index);
        return edits;
    }

    /// <summary>Replaces the state of one row.</summary>
    /// <param name="edit">New state.</param>
    /// <param name="position">Position among the new rows, or a negative number for a stored row.</param>
    /// <returns>Another state. A stored row that is the same as before leaves it.</returns>
    internal EditState Put(RowEdit edit, int position)
    {
        if (position >= 0)
        {
            return this with { Added = position == Added.Count ? Added.Add(edit) : Added.SetItem(position, edit) };
        }

        return this with { Stored = edit.IsChanged ? Stored.SetItem(edit.Key, edit) : Stored.Remove(edit.Key) };
    }
}
