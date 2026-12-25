// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Guides;

/// <summary>Finds a value in every column of a table, with the same rules as the search in the rows of a table.</summary>
internal static class ValueSearch
{
    /// <summary>Counts the rows of a table that contain a text.</summary>
    /// <param name="source">Source.</param>
    /// <param name="table">Table or view.</param>
    /// <param name="text">Searched text.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The match, which has no rows when the text is not found.</returns>
    internal static async Task<ValueMatch> FindAsync(GuideSource source, TableModel table, string text, CancellationToken cancellationToken)
    {
        var counts = new long[table.Columns.Count + 1];
        var result = await source.Session.ExecuteAsync(Count(source, table, text), cancellationToken).ConfigureAwait(false);
        await foreach (var row in result.Rows!.Rows.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            for (var index = 0; index < counts.Length; index++)
            {
                counts[index] = Convert.ToInt64(row[index], CultureInfo.InvariantCulture);
            }
        }

        var columns = new List<(string Name, long Rows)>();
        for (var index = 1; index < counts.Length; index++)
        {
            if (counts[index] != 0)
            {
                columns.Add((table.Columns[index - 1].Name, counts[index]));
            }
        }

        return new(table, counts[0], columns, Rows(source, table, text));
    }

    /// <summary>Writes the query that returns the rows with a text.</summary>
    /// <param name="source">Source.</param>
    /// <param name="table">Table or view.</param>
    /// <param name="text">Searched text.</param>
    /// <returns>The query.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Rows(GuideSource source, TableModel table, string text) => source.Dialect.Select(new(table, [], [], text));

    /// <summary>Writes the query that counts the rows and those of each column in one pass.</summary>
    /// <param name="source">Source.</param>
    /// <param name="table">Table or view.</param>
    /// <param name="text">Searched text.</param>
    /// <returns>The query.</returns>
    private static string Count(GuideSource source, TableModel table, string text)
    {
        var counts = SqlList.Map(table.Columns, column => $", count(CASE WHEN {Condition(source, table with { Columns = [column] }, text)} THEN 1 END)");
        return $"SELECT count(*){string.Concat(counts)} FROM {source.Dialect.Relation(table.Item)} WHERE {Condition(source, table, text)}";
    }

    /// <summary>Writes the condition that finds a text as the dialect does.</summary>
    /// <param name="source">Source.</param>
    /// <param name="table">Table with the searched columns.</param>
    /// <param name="text">Searched text.</param>
    /// <returns>The SQL condition.</returns>
    private static string Condition(GuideSource source, TableModel table, string text)
    {
        const string where = " WHERE ";
        var all = source.Dialect.Select(new(table, [], []));
        return source.Dialect.Select(new(table, [], [], text))[(all.Length + where.Length)..];
    }
}
