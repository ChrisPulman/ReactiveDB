// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace ReactiveDB.UI.Data.Admin;

/// <summary>Finds indexes that another index makes superfluous.</summary>
internal static class IndexAdvice
{
    /// <summary>Title of the index that stays.</summary>
    internal const string KeptBy = "Covered by";

    /// <summary>Columns of the result.</summary>
    private static readonly AdminColumn[] Columns =
    [
        new(AdminNames.Schema), new(AdminNames.Table), new(AdminNames.Index), new(AdminNames.Columns), new(KeptBy), new(AdminNames.Reason), new(AdminNames.Size, AdminFormat.Size),
    ];

    /// <summary>Compares the indexes of each table.</summary>
    /// <param name="indexes">Indexes in any order.</param>
    /// <returns>One row for each index that can be removed, the largest first.</returns>
    internal static AdminTable Find(IReadOnlyList<AdminIndex> indexes)
    {
        var tables = new Dictionary<(string Schema, string Table), List<AdminIndex>>();
        foreach (var index in indexes)
        {
            ref var list = ref CollectionsMarshal.GetValueRefOrAddDefault(tables, (index.Schema, index.Table), out _);
            list ??= [];
            list.Add(index);
        }

        var rows = new List<object?[]>();
        foreach (var table in tables.Values)
        {
            AddTable(rows, table);
        }

        rows.Sort(static (left, right) => AdminText.Compare(right[^1], left[^1]));
        return new AdminTable(Columns, [.. rows]).WithoutEmpty(AdminNames.Schema, AdminNames.Size);
    }

    /// <summary>Adds the superfluous indexes of one table.</summary>
    /// <param name="rows">Receives them.</param>
    /// <param name="indexes">Indexes of the table.</param>
    private static void AddTable(List<object?[]> rows, List<AdminIndex> indexes)
    {
        for (var position = 0; position < indexes.Count; position++)
        {
            var index = indexes[position];
            if (index.IsKey || index.Name.Length == 0)
            {
                continue;
            }

            for (var other = 0; other < indexes.Count; other++)
            {
                if (other == position || Compare(index, indexes[other], position > other) is not { } reason)
                {
                    continue;
                }

                var kept = indexes[other].Name.Length == 0 ? "the key" : indexes[other].Name;
                rows.Add([index.Schema, index.Table, index.Name, string.Join(", ", index.Parts), kept, reason, index.Bytes]);
                break;
            }
        }
    }

    /// <summary>Explains why an index is superfluous beside another.</summary>
    /// <param name="index">Candidate for removal.</param>
    /// <param name="other">Index that would stay.</param>
    /// <param name="isLater">Whether the candidate comes later, which decides between two equal indexes.</param>
    /// <returns>The reason, or null when both are needed.</returns>
    private static string? Compare(AdminIndex index, AdminIndex other, bool isLater)
    {
        if (index.Method != other.Method)
        {
            return null;
        }

        if (index.IsLookup)
        {
            return HasSameColumns(index.Parts, other.Parts) && IsPreferred(index, other, isLater) ? "Finds rows by the same columns." : null;
        }

        if (index.Parts.Length > other.Parts.Length || !IsPrefix(index.Parts, other.Parts))
        {
            return null;
        }

        if (index.Parts.Length < other.Parts.Length)
        {
            // A unique index guards its own columns, which a longer index does not.
            return index.IsUnique ? null : "Starts with the same columns, so the longer index can do its work.";
        }

        return IsPreferred(index, other, isLater) ? "Has the same columns in the same order." : null;
    }

    /// <summary>Decides which of two indexes with the same columns stays.</summary>
    /// <param name="index">Candidate for removal.</param>
    /// <param name="other">Index that would stay.</param>
    /// <param name="isLater">Whether the candidate comes later.</param>
    /// <returns>Whether the other one stays.</returns>
    private static bool IsPreferred(AdminIndex index, AdminIndex other, bool isLater) =>
        other.IsKey || (other.IsUnique && !index.IsUnique) || (other.IsUnique == index.IsUnique && isLater);

    /// <summary>Reports whether two indexes have the same columns in any order.</summary>
    /// <param name="parts">Columns of one index.</param>
    /// <param name="other">Columns of the other index.</param>
    /// <returns>Whether they do.</returns>
    private static bool HasSameColumns(string[] parts, string[] other) =>
        parts.Length == other.Length && Array.TrueForAll(parts, part => other.Contains(part, StringComparer.OrdinalIgnoreCase));

    /// <summary>Reports whether a list of columns starts another one.</summary>
    /// <param name="parts">Shorter list.</param>
    /// <param name="other">Longer list.</param>
    /// <returns>Whether it does.</returns>
    private static bool IsPrefix(string[] parts, string[] other)
    {
        for (var index = 0; index < parts.Length; index++)
        {
            if (!parts[index].Equals(other[index], StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }
}
