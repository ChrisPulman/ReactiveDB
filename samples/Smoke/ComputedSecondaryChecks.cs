// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks ordering by a hidden computed secondary key in published applications.</summary>
internal static class ComputedSecondaryChecks
{
    /// <summary>Verifies a bounded vectorized sort with a stored primary key and computed double secondary key.</summary>
    /// <returns>A task that completes when the plan and results have been checked.</returns>
    /// <exception cref="InvalidOperationException">The sort plan or result differed from the expected page.</exception>
    internal static async Task VerifyAsync()
    {
        const string query = "SELECT id FROM smoke_secondary ORDER BY priority ASC, reading * 2.0 DESC LIMIT 3 OFFSET 1";
        const string expectedPlan = "scan, top n, projection";
        const int firstId = 2;
        const int secondId = 3;
        const int thirdId = 1;
        int[] expectedIds = [firstId, secondId, thirdId];
        var token = CancellationToken.None;
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE smoke_secondary (id INTEGER, priority INTEGER, reading DOUBLE)", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO smoke_secondary VALUES (1, 1, 1.0), (2, 1, 3.0), (3, 1, 2.0), (4, 2, 9.0), (5, 0, 10.0)",
            token).ConfigureAwait(false);

        var plan = await database.Current.QuerySql($"EXPLAIN {query}", token)
            .FirstAsync(static row => row["explain_key"] is "vectorized", token).ConfigureAwait(false);
        var rows = await database.Current.QuerySql(query, token).ToArrayAsync(token).ConfigureAwait(false);
        if (!Equals(plan["explain_value"], expectedPlan) || rows.Length != expectedIds.Length)
        {
            throw new InvalidOperationException("Computed secondary ordering plan or row count did not match.");
        }

        for (var index = 0; index < rows.Length; index++)
        {
            if (!Equals(rows[index]["id"], expectedIds[index]))
            {
                throw new InvalidOperationException("Computed secondary ordering returned an unexpected row.");
            }
        }
    }
}
