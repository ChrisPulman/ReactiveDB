// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>Writes numbers and lists for people.</summary>
internal static class Counts
{
    /// <summary>Most names in one sentence.</summary>
    private const int MostNames = 8;

    /// <summary>Writes the number of rows of a table.</summary>
    /// <param name="table">Table.</param>
    /// <returns>The number, or a few words when it is not known.</returns>
    internal static string Rows(TableModel table) => table.Rows switch
    {
        null or < 0 => "an unknown number of rows",
        { } rows when !table.IsExactCount => $"about {Of(rows, "row")}",
        { } rows => Of(rows, "row"),
    };

    /// <summary>Writes a number with its noun.</summary>
    /// <param name="count">Number.</param>
    /// <param name="noun">Noun for one item.</param>
    /// <returns>The text.</returns>
    internal static string Of(long count, string noun) => count == 1 ? $"1 {noun}" : $"{count:N0} {noun}s";

    /// <summary>Joins names and counts the ones that do not fit.</summary>
    /// <param name="names">Names.</param>
    /// <returns>The list.</returns>
    internal static string List(IReadOnlyList<string> names)
    {
        if (names.Count <= MostNames)
        {
            return string.Join(", ", names);
        }

        var first = new string[MostNames];
        for (var index = 0; index < first.Length; index++)
        {
            first[index] = names[index];
        }

        return $"{string.Join(", ", first)} and {names.Count - MostNames:N0} more";
    }
}
