// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using ReactiveDB;

namespace Smoke;

/// <summary>Checks ranked extrema lists through the Native AOT SQL consumer.</summary>
internal static class RankedExtremaChecks
{
    /// <summary>Checks grouped and partitioned MIN/MAX return sorted non-null values with duplicates.</summary>
    /// <returns>Completion of ranked extrema verification.</returns>
    /// <exception cref="InvalidOperationException">A grouped or windowed result is incorrect.</exception>
    internal static async Task VerifyAsync()
    {
        const int expectedRows = 5;
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE extrema_input (id INTEGER, g INTEGER, v INTEGER)", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("INSERT INTO extrema_input VALUES (1, 1, 3), (2, 1, 1), (3, 1, 2), (4, 1, 2), (5, 1, NULL)", token).ConfigureAwait(false);
        var grouped = await database.Current.QuerySql(
            "SELECT MIN(v, 3) AS low, MAX(v, 3) AS high FROM extrema_input GROUP BY g",
            token).SingleAsync(token).ConfigureAwait(false);
        RequireExtrema(grouped);
        var windowed = await database.Current.QuerySql(
            "SELECT MIN(v, 3) OVER (PARTITION BY g) AS low, MAX(v, 3) OVER (PARTITION BY g) AS high FROM extrema_input",
            token).ToArrayAsync(token).ConfigureAwait(false);
        if (windowed.Length != expectedRows)
        {
            throw new InvalidOperationException("Ranked extrema window cardinality smoke failed.");
        }

        foreach (var row in windowed)
        {
            RequireExtrema(row);
        }
    }

    /// <summary>Checks ascending minima, descending maxima and duplicate retention.</summary>
    /// <param name="row">Grouped or windowed result row.</param>
    /// <exception cref="InvalidOperationException">An extrema list differs from the sorted reference.</exception>
    private static void RequireExtrema(IReadOnlyDictionary<string, object?> row)
    {
        const int maximum = 3;
        if (!Matches(row["low"], 1))
        {
            throw new InvalidOperationException("Ranked minima list smoke failed.");
        }

        if (!Matches(row["high"], maximum))
        {
            throw new InvalidOperationException("Ranked maxima list smoke failed.");
        }
    }

    /// <summary>Compares one ranked list against its expected first value and repeated tail.</summary>
    /// <param name="value">SQL list result.</param>
    /// <param name="first">Expected first element.</param>
    /// <returns>Whether the typed values match.</returns>
    private static bool Matches(object? value, int first)
    {
        const int count = 3;
        const int middle = 2;
        return value is IList list && list.Count == count
            && Equals(list[0], first) && Equals(list[1], middle) && Equals(list[middle], middle);
    }
}
