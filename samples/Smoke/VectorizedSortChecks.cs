// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks mixed-key vectorized ordering in published applications.</summary>
internal static class VectorizedSortChecks
{
    /// <summary>Verifies bounded and full ordering, including stable peers and null keys.</summary>
    /// <param name="database">Application database.</param>
    /// <returns>Whether the plans and results match.</returns>
    internal static async Task<bool> VerifyAsync(Database database)
    {
        const int One = 1;
        const int Two = 2;
        const int Three = 3;
        const int Four = 4;
        const int Five = 5;
        const int Six = 6;
        const string Ordered = "SELECT id FROM smoke_sort ORDER BY k ASC NULLS LAST, label DESC NULLS FIRST";
        const string TopPlan = "scan, top n, projection";
        const string SortPlan = "scan, sort, projection";
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE smoke_sort (id INTEGER, k INTEGER, label VARCHAR)", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("INSERT INTO smoke_sort VALUES (1, 1, 'a'), (2, 1, 'b'), (3, 1, 'b'), (4, 1, NULL), (5, 2, 'z'), (6, NULL, 'x')", token).ConfigureAwait(false);

        return await VerifyQueryAsync(database, $"{Ordered} LIMIT 2 OFFSET 1", TopPlan, [Two, Three]).ConfigureAwait(false)
            && await VerifyQueryAsync(database, Ordered, SortPlan, [Four, Two, Three, One, Five, Six]).ConfigureAwait(false)
            && await VerifyQueryAsync(database, $"{Ordered} FETCH FIRST 2 ROWS WITH TIES", SortPlan, [Four, Two, Three]).ConfigureAwait(false);
    }

    /// <summary>Checks the physical plan and ordered identifiers for a query.</summary>
    /// <param name="database">Application database.</param>
    /// <param name="query">Ordered query to execute.</param>
    /// <param name="expectedPlan">Expected vectorized operators.</param>
    /// <param name="expectedIds">Expected identifiers in order.</param>
    /// <returns>Whether the plan and results match.</returns>
    private static async Task<bool> VerifyQueryAsync(Database database, string query, string expectedPlan, int[] expectedIds)
    {
        var token = CancellationToken.None;
        var plan = await database.Current.QuerySql($"EXPLAIN {query}", token).FirstAsync(static row => row["explain_key"] is "vectorized").ConfigureAwait(false);
        var rows = await database.Current.QuerySql(query, token).ToArrayAsync().ConfigureAwait(false);
        if (!Equals(plan["explain_value"], expectedPlan) || rows.Length != expectedIds.Length)
        {
            return false;
        }

        for (var index = 0; index < rows.Length; index++)
        {
            if (!Equals(rows[index]["id"], expectedIds[index]))
            {
                return false;
            }
        }

        return true;
    }
}
