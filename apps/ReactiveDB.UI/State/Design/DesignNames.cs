// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>Suggests names for new parts of a database.</summary>
internal static class DesignNames
{
    /// <summary>Longest suggested name. PostgreSQL cuts longer ones.</summary>
    private const int MaximumLength = 60;

    /// <summary>Ending of index names.</summary>
    private const string IndexEnding = "_idx";

    /// <summary>Characters of a long table name that an index name always keeps.</summary>
    private const int TableLength = 20;

    /// <summary>Finds a name that is not in use.</summary>
    /// <param name="name">Wanted name.</param>
    /// <param name="used">Names in use.</param>
    /// <param name="ending">End of the name, which stays when the rest is too long.</param>
    /// <returns>The name, with a number when it is taken.</returns>
    internal static string Unique(string name, IReadOnlyList<string> used, string ending = "")
    {
        var start = $"{name[..Math.Min(name.Length, MaximumLength - ending.Length)]}{ending}";
        var result = start;
        var taken = new HashSet<string>(used, StringComparer.OrdinalIgnoreCase);
        for (var number = 2; taken.Contains(result); number++)
        {
            result = string.Create(CultureInfo.InvariantCulture, $"{start}_{number}");
        }

        return result;
    }

    /// <summary>Suggests the name of an index.</summary>
    /// <param name="table">Table.</param>
    /// <param name="parts">Columns and expressions.</param>
    /// <param name="ignored">Name of the index that is being changed, or null.</param>
    /// <returns>A name that no other index of the table has.</returns>
    internal static string Index(TableModel table, IReadOnlyList<string> parts, string? ignored = null)
    {
        var words = new List<string>();
        foreach (var part in parts)
        {
            words.Add(Simple(part));
        }

        _ = words.RemoveAll(static word => word.Length == 0);
        var used = new List<string>();
        var columns = string.Join('_', words);
        var start = Simple(table.Item.Name);
        var length = Math.Max(TableLength, MaximumLength - IndexEnding.Length - columns.Length - 1);
        foreach (var index in table.Indexes)
        {
            if (index.Name != ignored)
            {
                used.Add(index.Name);
            }
        }

        // A long table name makes room for the columns, which tell the indexes of a table apart.
        start = start.Length > length ? start[..length] : start;
        return Unique($"{start}_{columns}".Trim('_'), used, IndexEnding);
    }

    /// <summary>Keeps letters, digits and underscores.</summary>
    /// <param name="text">Name or expression.</param>
    /// <returns>Text that is a plain SQL name.</returns>
    internal static string Simple(string text)
    {
        var result = new System.Text.StringBuilder(text.Length);
        foreach (var character in text)
        {
            if (char.IsAsciiLetterOrDigit(character))
            {
                _ = result.Append(char.ToLowerInvariant(character));
            }
            else if (result.Length != 0 && result[^1] != '_')
            {
                _ = result.Append('_');
            }
        }

        return result.ToString().Trim('_');
    }
}
