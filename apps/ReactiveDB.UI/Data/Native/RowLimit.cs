// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.UI.Data.Native;

/// <summary>Adds a row limit to sorted queries, which would otherwise sort rows that nobody reads.</summary>
internal static class RowLimit
{
    /// <summary>Words that already limit rows, or change what a trailing limit means.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> Limits =
        NativeWords.Lookup("LIMIT", "OFFSET", "FETCH", "SAMPLE", "TABLESAMPLE", "FOR", "INTO");

    /// <summary>Limits a single sorted SELECT to one row more than the caller keeps, so that it can still tell that rows remain.</summary>
    /// <param name="sql">One query.</param>
    /// <param name="rows">Rows kept by the caller, or zero for all.</param>
    /// <returns>The limited query, or the original text when a limit could change its meaning.</returns>
    internal static string Apply(string sql, int rows)
    {
        // The limit starts a new line because the query can end with a comment.
        return rows is > 0 and < int.MaxValue && IsSorted(sql) ? string.Create(CultureInfo.InvariantCulture, $"{sql}\nLIMIT {rows + 1}") : sql;
    }

    /// <summary>Recognizes a query that sorts all its rows and does not limit them.</summary>
    /// <param name="sql">One query.</param>
    /// <returns>Whether a trailing limit keeps its meaning.</returns>
    private static bool IsSorted(string sql)
    {
        var words = new SqlWords(sql);
        if (!words.MoveNext() || words.Depth != 0 || !(Is(words.Current, "SELECT") || Is(words.Current, "WITH")))
        {
            return false;
        }

        var ordering = false;
        var sorted = false;
        while (words.MoveNext())
        {
            if (words.Depth != 0)
            {
                continue;
            }

            if (Limits.Contains(words.Current))
            {
                return false;
            }

            sorted |= ordering && Is(words.Current, "BY");
            ordering = Is(words.Current, "ORDER");
        }

        return sorted;
    }

    /// <summary>Compares a keyword without regard to case.</summary>
    /// <param name="word">Input word.</param>
    /// <param name="keyword">Expected keyword.</param>
    /// <returns>Whether they match.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool Is(ReadOnlySpan<char> word, string keyword) => word.Equals(keyword, StringComparison.OrdinalIgnoreCase);
}
