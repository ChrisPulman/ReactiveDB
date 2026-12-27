// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Runs the SQL binding and execution checks against one database.</summary>
internal static class SqlExecutionChecks
{
    /// <summary>Verifies operators, session state and portable text before loading the numbers table.</summary>
    /// <param name="database">Database shared by smoke checks.</param>
    /// <returns>Whether each check succeeded in sequence.</returns>
    internal static async Task<bool> VerifyAsync(Database database) =>
        await VerifyOperatorsAsync(database).ConfigureAwait(false)
        && await SqlSessionChecks.VerifyAsync(database).ConfigureAwait(false)
        && await PortableChecks.VerifyTextAsync(database.Current).ConfigureAwait(false);

    /// <summary>Checks subqueries, recursion and joins after the numbers table is populated.</summary>
    /// <param name="database">Database containing the populated numbers table.</param>
    /// <returns>Whether all four queries produced their expected values.</returns>
    internal static async Task<bool> VerifyNumberQueriesAsync(Database database)
    {
        const string nested = "SELECT (SELECT MAX(id) FROM numbers) AS peak WHERE 1 IN (SELECT id FROM numbers) AND 1 >= ALL (SELECT id FROM numbers)";

        var nestedRow = await database.Current.QuerySql(nested, CancellationToken.None).SingleAsync().ConfigureAwait(false);

        if (nestedRow["peak"] is not 1)
        {
            return false;
        }

        const string correlated = "SELECT (SELECT MAX(b.id) FROM numbers b WHERE b.id = a.id) AS peak FROM numbers a WHERE EXISTS (SELECT 1 FROM range(1, 2) t(i) WHERE t.i = a.id)";

        var correlatedRow = await database.Current.QuerySql(correlated, CancellationToken.None).SingleAsync().ConfigureAwait(false);

        if (correlatedRow["peak"] is not 1)
        {
            return false;
        }

        const string recursion = "WITH RECURSIVE t(n) AS (SELECT 1 UNION SELECT n + 1 FROM t WHERE n < 5) SELECT MAX(n) AS peak FROM t";

        var last = await database.Current.QuerySql(recursion, CancellationToken.None).SingleAsync().ConfigureAwait(false);

        const int expectedPeak = 5;

        if (last["peak"] is not expectedPeak)
        {
            return false;
        }

        const string joinQuery = "SELECT a.id FROM numbers AS a JOIN range(2) b(id) ON b.id IS NOT DISTINCT FROM a.id JOIN numbers c ON c.id = a.id WHERE c.id > 0";

        var matched = await database.Current.QuerySql(joinQuery, CancellationToken.None).SingleAsync().ConfigureAwait(false);

        return matched["id"] is 1 && await PackedExecutionChecks.VerifyAsync(database).ConfigureAwait(false);
    }

    /// <summary>Checks macro scopes, windows, extended math and typed batch operators.</summary>
    /// <param name="database">Database shared by smoke checks.</param>
    /// <returns>Whether each operator produced the expected output.</returns>
    private static async Task<bool> VerifyOperatorsAsync(Database database) =>
        await WriteRetryChecks.VerifyAsync().ConfigureAwait(false)
        && await MacroScopeChecks.VerifyAsync(database).ConfigureAwait(false)
        && await ListUnnestChecks.VerifyAsync(database).ConfigureAwait(false)
        && await ExtendedMathChecks.VerifyAsync(database).ConfigureAwait(false)
        && await WindowOrdinalChecks.VerifyAsync(database).ConfigureAwait(false)
        && await VectorizedMembershipChecks.VerifyAsync(database).ConfigureAwait(false)
        && await VectorizedGroupChecks.VerifyAsync(database).ConfigureAwait(false)
        && await VectorizedComputedChecks.VerifyAsync(database).ConfigureAwait(false)
        && await ReductionSchemaChecks.VerifyAsync().ConfigureAwait(false)
        && await VectorizedSortChecks.VerifyAsync(database).ConfigureAwait(false);
}
