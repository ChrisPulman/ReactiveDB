// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>Reads lists of columns and expressions that a person typed.</summary>
internal static class SqlParts
{
    /// <summary>Splits a list at the commas that are not inside parentheses or quotes.</summary>
    /// <param name="text">List.</param>
    /// <returns>The parts. Quoted names lose their quotes.</returns>
    internal static IReadOnlyList<string> Split(string text)
    {
        var parts = new List<string>();
        var tokens = new SqlTokens(text);
        var start = 0;
        while (tokens.MoveNext())
        {
            if (tokens.Depth != 0 || tokens.Current is not ",")
            {
                continue;
            }

            Add(parts, text[start..tokens.Start]);
            start = tokens.End;
        }

        Add(parts, text[start..]);
        return parts;
    }

    /// <summary>Joins column names to a list that <see cref="Split"/> reads.</summary>
    /// <param name="names">Column names.</param>
    /// <returns>The list.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Join(IReadOnlyList<string> names) => SqlList.Join(names, static name => IsPlain(name) ? name : SqlName.Quote(name, '"', '"'));

    /// <summary>Reports whether a part needs no quotes in a list.</summary>
    /// <param name="part">Column name or expression.</param>
    /// <returns>Whether splitting a list keeps it as it is.</returns>
    private static bool IsPlain(string part) => SqlName.IsSimple(part) || part.Contains('(', StringComparison.Ordinal) || part.EndsWith(" DESC", StringComparison.OrdinalIgnoreCase);

    /// <summary>Adds a part unless it is empty.</summary>
    /// <param name="parts">Receives the part.</param>
    /// <param name="text">Text.</param>
    private static void Add(List<string> parts, string text)
    {
        var part = text.Trim();
        if (part.Length == 0)
        {
            return;
        }

        var tokens = new SqlTokens(part);
        var isName = tokens.MoveNext() && tokens.Kind is SqlTokenKind.Name && tokens.End == part.Length;
        parts.Add(isName ? tokens.Name : part);
    }
}
