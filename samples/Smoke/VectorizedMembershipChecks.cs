// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks nullable membership and negated range filters in published applications.</summary>
internal static class VectorizedMembershipChecks
{
    /// <summary>Verifies numeric and text predicates against a table containing nulls.</summary>
    /// <param name="database">Application database.</param>
    /// <returns>Whether the vectorized plans and filtered identifiers match.</returns>
    internal static async Task<bool> VerifyAsync(Database database)
    {
        const int second = 2;
        const int third = 3;
        const int fifth = 5;
        const int sixth = 6;
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE smoke_membership (id INTEGER, reading DOUBLE, label VARCHAR)", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO smoke_membership VALUES (1, 1.5, 'alpha'), (2, 2.5, 'beta'), (3, NULL, 'beta'), "
            + "(4, 3.5, NULL), (5, 2.5, 'gamma'), (6, 9.5, 'beta')", token).ConfigureAwait(false);

        return await VerifyQueryAsync(database, "reading IN (1.5, NULL)", [1], token).ConfigureAwait(false)
            && await VerifyQueryAsync(database, "reading NOT IN (1.5, NULL)", [], token).ConfigureAwait(false)
            && await VerifyQueryAsync(database, "label IN ('beta', NULL)", [second, third, sixth], token).ConfigureAwait(false)
            && await VerifyQueryAsync(database, "label NOT IN ('alpha', 'gamma')", [second, third, sixth], token).ConfigureAwait(false)
            && await VerifyQueryAsync(database, "NOT (NOT (reading BETWEEN 2.0 AND 3.0)) AND label IN ('beta', 'gamma')", [second, fifth], token).ConfigureAwait(false);
    }

    /// <summary>Checks a vectorized filter's plan and unordered output identifiers.</summary>
    /// <param name="database">Application database.</param>
    /// <param name="predicate">Filter expression.</param>
    /// <param name="expected">Expected identifiers.</param>
    /// <param name="token">Cancellation token for queries.</param>
    /// <returns>Whether the plan and results match.</returns>
    private static async Task<bool> VerifyQueryAsync(Database database, string predicate, int[] expected, CancellationToken token)
    {
        var query = $"SELECT id FROM smoke_membership WHERE {predicate}";
        var plan = await database.Current.QuerySql($"EXPLAIN {query}", token).FirstAsync(static row => row["explain_key"] is "vectorized", token).ConfigureAwait(false);
        var rows = await database.Current.QuerySql(query, token).ToArrayAsync(token).ConfigureAwait(false);
        if (plan["explain_value"] is not "scan, filter, projection" || rows.Length != expected.Length)
        {
            return false;
        }

        foreach (var id in expected)
        {
            if (!Array.Exists(rows, row => Equals(row["id"], id)))
            {
                return false;
            }
        }

        return true;
    }
}
