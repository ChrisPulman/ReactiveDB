// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks filtered mixed-key aggregation in published applications.</summary>
internal static class VectorizedGroupChecks
{
    /// <summary>Verifies the plan and grouped results, including null keys and values.</summary>
    /// <param name="database">Application database.</param>
    /// <returns>Whether the plan and results match.</returns>
    internal static async Task<bool> VerifyAsync(Database database)
    {
        const string Label = "label";
        const string Total = "total";
        const long Pair = 2L;
        const decimal PairTotal = 2M;
        const decimal MissingKeyTotal = 4M;
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE smoke_groups (k INTEGER, label VARCHAR, amount INTEGER, included INTEGER)", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("INSERT INTO smoke_groups VALUES (1, 'a', 2, 1), (1, 'a', NULL, 1), (NULL, 'a', 4, 1), (1, NULL, NULL, 1), (1, 'a', 99, 0)", token).ConfigureAwait(false);
        const string query = "SELECT k, label, COUNT(*) AS n, COUNT(amount) AS c, SUM(amount) AS total FROM smoke_groups WHERE included = 1 GROUP BY k, label";
        var plan = await database.Current.QuerySql($"EXPLAIN {query}", token).FirstAsync(static row => row["explain_key"] is "vectorized").ConfigureAwait(false);
        var rows = await database.Current.QuerySql(query, token).ToArrayAsync().ConfigureAwait(false);
        return plan["explain_value"] is "scan, filter, grouped aggregate"
            && rows.Length == 3
            && Array.Exists(rows, static row => row["k"] is 1 && row[Label] is "a" && row["n"] is Pair && row["c"] is 1L && row[Total] is PairTotal)
            && Array.Exists(rows, static row => row["k"] is null && row[Label] is "a" && row["n"] is 1L && row["c"] is 1L && row[Total] is MissingKeyTotal)
            && Array.Exists(rows, static row => row["k"] is 1 && row[Label] is null && row["n"] is 1L && row["c"] is 0L && row[Total] is null);
    }
}
