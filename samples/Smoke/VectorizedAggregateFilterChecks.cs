// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks vectorized grouped aggregate filters in published applications.</summary>
internal static class VectorizedAggregateFilterChecks
{
    /// <summary>Checks filtered aggregates preserve groups with no matching rows.</summary>
    /// <param name="database">Application database.</param>
    /// <param name="token">Cancellation token for SQL operations.</param>
    /// <returns>Whether the plan and grouped results match.</returns>
    internal static async Task<bool> VerifyAsync(Database database, CancellationToken token)
    {
        const int secondGroup = 2;
        const int expectedGroups = 3;
        const long firstRows = 3;
        const long secondRows = 2;
        const long firstMatches = 2;
        const decimal firstTotal = 10M;
        const decimal nullKeyTotal = 4M;
        _ = await database.ExecuteSqlAsync("CREATE TABLE smoke_aggregate_filter (group_id INTEGER, amount INTEGER, selected INTEGER)", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO smoke_aggregate_filter VALUES (1, 10, 1), (1, 20, 0), (1, NULL, 1), "
            + "(2, 3, 0), (2, 8, NULL), (NULL, 4, 1)", token).ConfigureAwait(false);
        const string query = "SELECT group_id, COUNT(*) AS rows_count, COUNT(*) FILTER (WHERE selected = 1) AS matches, "
            + "SUM(amount) FILTER (WHERE selected = 1) AS total FROM smoke_aggregate_filter GROUP BY group_id";
        var plan = await database.Current.QuerySql($"EXPLAIN {query}", token).FirstAsync(static row => row["explain_key"] is "vectorized", token).ConfigureAwait(false);
        var rows = await database.Current.QuerySql(query, token).ToArrayAsync(token).ConfigureAwait(false);
        return plan["explain_value"] is "scan, aggregate filter, grouped aggregate"
            && rows.Length == expectedGroups
            && HasGroup(rows, 1, firstRows, firstMatches, firstTotal)
            && HasGroup(rows, secondGroup, secondRows, 0L, null)
            && HasGroup(rows, null, 1L, 1L, nullKeyTotal);
    }

    /// <summary>Finds a group with the expected counts and filtered sum.</summary>
    /// <param name="rows">Grouped query output.</param>
    /// <param name="key">Expected nullable group key.</param>
    /// <param name="count">Expected unfiltered count.</param>
    /// <param name="matches">Expected filtered count.</param>
    /// <param name="total">Expected filtered sum.</param>
    /// <returns>Whether a matching group exists.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool HasGroup(IReadOnlyDictionary<string, object?>[] rows, int? key, long count, long matches, decimal? total) =>
        Array.Exists(rows, row => Equals(row["group_id"], key) && Equals(row["rows_count"], count)
            && Equals(row["matches"], matches) && Equals(row["total"], total));
}
