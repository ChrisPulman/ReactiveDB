// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Searches and writes short ordered lists of names.</summary>
internal static class NameList
{
    /// <summary>Finds an exact name.</summary>
    /// <param name="names">Names.</param>
    /// <param name="name">Name to find.</param>
    /// <returns>Whether the list has it.</returns>
    internal static bool Contains(IReadOnlyList<string> names, string name)
    {
        foreach (var candidate in names)
        {
            if (candidate == name)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Compares two lists without regard to case.</summary>
    /// <param name="left">First list.</param>
    /// <param name="right">Second list.</param>
    /// <returns>Whether they have the same names in the same order.</returns>
    internal static bool AreEqual(IReadOnlyList<string> left, IReadOnlyList<string> right)
    {
        if (left.Count != right.Count)
        {
            return false;
        }

        for (var index = 0; index < left.Count; index++)
        {
            if (!left[index].Equals(right[index], StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Writes names as an SQL list.</summary>
    /// <param name="names">Exact names.</param>
    /// <param name="quote">Quotes one name.</param>
    /// <returns>Names separated by commas.</returns>
    internal static string Write(IReadOnlyList<string> names, Func<string, string> quote)
    {
        var sql = new StringBuilder();
        foreach (var name in names)
        {
            _ = sql.Append(sql.Length == 0 ? null : ", ").Append(quote(name));
        }

        return sql.ToString();
    }
}
