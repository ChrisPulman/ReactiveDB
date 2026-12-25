// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Prepares queries that SQL Server stores or puts inside another query.</summary>
internal static class SqlServerQuery
{
    /// <summary>Removes the order of a query. Stored rows and views have none, and the server refuses such a query unless the order selects its rows.</summary>
    /// <param name="query">Query.</param>
    /// <returns>The query without an ORDER BY that only sorts.</returns>
    internal static string Unordered(string query)
    {
        var tokens = new SqlTokens(query) { HasLists = false };
        var (start, hasTop) = (-1, false);
        while (tokens.MoveNext())
        {
            if (tokens.Depth != 0)
            {
                continue;
            }

            if (tokens.Is("SELECT"))
            {
                hasTop = false;
            }
            else if (tokens.Is("TOP"))
            {
                hasTop = true;
            }
            else if (tokens.Is("ORDER") && !hasTop)
            {
                start = tokens.Start;
            }
            else if (EndsOrder(tokens.Current))
            {
                start = -1;
            }
        }

        return start < 0 ? query : query[..start].TrimEnd();
    }

    /// <summary>Reports whether a word follows an order that must stay, because it selects rows or something else depends on it.</summary>
    /// <param name="word">Word.</param>
    /// <returns>Whether the query stays as it is.</returns>
    private static bool EndsOrder(ReadOnlySpan<char> word) =>
        word.Equals("OFFSET", StringComparison.OrdinalIgnoreCase)
        || word.Equals("FOR", StringComparison.OrdinalIgnoreCase)
        || word.Equals("OPTION", StringComparison.OrdinalIgnoreCase)
        || word.Equals("WITH", StringComparison.OrdinalIgnoreCase);
}
