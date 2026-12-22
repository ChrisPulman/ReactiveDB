// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks computed grouped reductions in the published Native AOT consumer.</summary>
internal static class ComputedReductionChecks
{
    /// <summary>Checks computed grouping keys and filtered arithmetic aggregate inputs.</summary>
    /// <returns>Completion of grouped reduction verification.</returns>
    /// <exception cref="InvalidOperationException">The lowered plan or aggregate results are incorrect.</exception>
    internal static async Task VerifyAsync()
    {
        const int expectedGroups = 2;
        const decimal evenTotal = 6M;
        const decimal oddTotal = 8M;
        const long distinctCount = 1L;
        const string query = "SELECT id % 2 AS bucket, SUM(amount * 2) FILTER (WHERE amount > 2) AS total, "
            + "COUNT(DISTINCT amount + 1) FILTER (WHERE amount > 2) AS n FROM reduction_input GROUP BY id % 2";
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE reduction_input (id INTEGER, amount INTEGER)", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("INSERT INTO reduction_input VALUES (0, 2), (2, 3), (1, 4), (3, NULL)", token).ConfigureAwait(false);
        var plan = await database.Current.QuerySql($"EXPLAIN {query}", token)
            .FirstAsync(static row => row["explain_key"] is "vectorized", token).ConfigureAwait(false);
        var rows = await database.Current.QuerySql(query, token).ToArrayAsync(token).ConfigureAwait(false);
        if (plan["explain_value"] is not "scan, aggregate filter, computed input, grouped aggregate"
            || rows.Length != expectedGroups
            || !Array.Exists(rows, static row => row["total"] is evenTotal && row["n"] is distinctCount)
            || !Array.Exists(rows, static row => row["total"] is oddTotal && row["n"] is distinctCount))
        {
            throw new InvalidOperationException("Computed grouped reduction smoke failed.");
        }
    }
}
