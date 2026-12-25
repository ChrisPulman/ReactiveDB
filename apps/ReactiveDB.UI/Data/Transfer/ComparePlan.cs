// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Everything that a comparison needs to know.</summary>
/// <param name="Left">First side.</param>
/// <param name="Right">Second side.</param>
/// <param name="Key">Columns that identify a row.</param>
/// <param name="Columns">Columns whose differences count.</param>
internal sealed record ComparePlan(CompareTable Left, CompareTable Right, IReadOnlyList<string> Key, IReadOnlyList<string> Columns)
{
    /// <summary>Name of a column that usually identifies a row.</summary>
    private const string KeyName = "id";

    /// <summary>Creates a plan with the usual key and all common columns except row versions, which every server counts for itself.</summary>
    /// <param name="left">First side.</param>
    /// <param name="right">Second side.</param>
    /// <returns>Plan. Its key is empty when the sides have no column in common.</returns>
    internal static ComparePlan Suggest(CompareTable left, CompareTable right)
    {
        var common = Common(left.Side.Table, right.Side.Table);
        return new(left, right, SuggestKey(left.Side.Table, right.Side.Table, common), common.FindAll(name => left.Side.Table.Column(name)?.Type is not ColumnModel.RowVersion));
    }

    /// <summary>Lists the columns that both sides have, in the order of the first one.</summary>
    /// <param name="left">First table.</param>
    /// <param name="right">Second table.</param>
    /// <returns>Names in the first table.</returns>
    internal static List<string> Common(TableModel left, TableModel right)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var column in right.Columns)
        {
            if (!RowIdentity.IsHidden(column))
            {
                _ = names.Add(column.Name);
            }
        }

        var common = new List<string>();
        foreach (var column in left.Columns)
        {
            if (!RowIdentity.IsHidden(column) && names.Contains(column.Name))
            {
                common.Add(column.Name);
            }
        }

        return common;
    }

    /// <summary>Gets a side.</summary>
    /// <param name="isRight">Whether the second side is wanted.</param>
    /// <returns>Side.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal CompareTable SideOf(bool isRight) => isRight ? Right : Left;

    /// <summary>Selects the primary key or a unique key of either side, otherwise a column named like a key, otherwise the first column.</summary>
    /// <param name="left">First table.</param>
    /// <param name="right">Second table.</param>
    /// <param name="common">Columns that both have.</param>
    /// <returns>Names in the first table.</returns>
    private static List<string> SuggestKey(TableModel left, TableModel right, List<string> common)
    {
        foreach (var key in (IReadOnlyList<string>[])[left.RowKey, right.RowKey])
        {
            var found = common.FindAll(name => ContainsName(key, name));
            if (found.Count != 0 && found.Count == key.Count)
            {
                return found;
            }
        }

        var named = common.Find(static name => name.Equals(KeyName, StringComparison.OrdinalIgnoreCase))
            ?? common.Find(static name => name.EndsWith(KeyName, StringComparison.OrdinalIgnoreCase));
        return named is null ? common.GetRange(0, Math.Min(common.Count, 1)) : [named];
    }

    /// <summary>Searches for a name without regard to case.</summary>
    /// <param name="names">Names.</param>
    /// <param name="name">Wanted name.</param>
    /// <returns>Whether it is there.</returns>
    private static bool ContainsName(IReadOnlyList<string> names, string name)
    {
        foreach (var candidate in names)
        {
            if (candidate.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
