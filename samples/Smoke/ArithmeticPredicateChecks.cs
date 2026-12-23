// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks arithmetic selection and aggregate filters in the Native AOT consumer.</summary>
internal static class ArithmeticPredicateChecks
{
    /// <summary>Checks typed projections, null rejection and vector plans for arithmetic predicates.</summary>
    /// <returns>Completion of arithmetic predicate verification.</returns>
    /// <exception cref="InvalidOperationException">The plan or result differs from the expected SQL semantics.</exception>
    internal static async Task VerifyAsync()
    {
        const int selectedRows = 2;
        const int firstId = 2;
        const int lastId = 3;
        const decimal total = 7M;
        const string scan = "SELECT id, label FROM arithmetic_input WHERE amount + 2 >= 5 ORDER BY id";
        const string aggregate = "SELECT COUNT(*) FILTER (WHERE amount * 2 > 6) AS n, "
            + "SUM(amount) FILTER (WHERE amount + 1 >= 4) AS total FROM arithmetic_input WHERE amount - 1 >= 1";
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE arithmetic_input (id INTEGER, label VARCHAR, amount INTEGER)", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO arithmetic_input VALUES (1, 'excluded', 1), (2, 'first', 3), (3, 'last', 4), (4, 'null', NULL)",
            token).ConfigureAwait(false);
        var rows = await database.Current.QuerySql(scan, token).ToArrayAsync(token).ConfigureAwait(false);
        if (rows.Length != selectedRows || rows[0]["id"] is not firstId || rows[0]["label"] is not "first"
            || rows[1]["id"] is not lastId || rows[1]["label"] is not "last")
        {
            throw new InvalidOperationException("Arithmetic predicate projection smoke failed.");
        }

        await RequirePlanAsync(database, aggregate, "scan, filter, aggregate filter, aggregate").ConfigureAwait(false);
        var result = await database.Current.QuerySql(aggregate, token).SingleAsync(token).ConfigureAwait(false);
        if (result["n"] is not 1L || result["total"] is not total)
        {
            throw new InvalidOperationException("Arithmetic aggregate filter smoke failed.");
        }

        const string unorderedScan = "SELECT id, label FROM arithmetic_input WHERE amount + 2 >= 5";
        await RequirePlanAsync(database, unorderedScan, "scan, filter, projection").ConfigureAwait(false);
    }

    /// <summary>Requires EXPLAIN to confirm vectorized predicate lowering.</summary>
    /// <param name="database">SQL database.</param>
    /// <param name="sql">Query to inspect.</param>
    /// <param name="expected">Expected operator sequence.</param>
    /// <returns>Completion of plan verification.</returns>
    /// <exception cref="InvalidOperationException">The query falls back or reports another plan.</exception>
    private static async Task RequirePlanAsync(Database database, string sql, string expected)
    {
        var plan = await database.Current.QuerySql($"EXPLAIN {sql}", CancellationToken.None)
            .FirstAsync(static row => row["explain_key"] is "vectorized").ConfigureAwait(false);
        if (!Equals(plan["explain_value"], expected))
        {
            throw new InvalidOperationException("Arithmetic predicate vector plan smoke failed.");
        }
    }
}
