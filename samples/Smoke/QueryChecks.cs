// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Exercises subquery, recursion, join and window SQL against the in-memory catalog.</summary>
internal static class QueryChecks
{
    /// <summary>Checks the SQL query shapes over a catalog whose <c>numbers</c> table holds the single row 1.</summary>
    /// <param name="snapshot">Catalog containing the <c>numbers</c> table.</param>
    /// <returns>Whether every query returned the expected row.</returns>
    internal static async Task<bool> VerifyAsync(DatabaseSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        const string nested = "SELECT (SELECT MAX(id) FROM numbers) AS peak WHERE 1 IN (SELECT id FROM numbers) AND 1 >= ALL (SELECT id FROM numbers)";
        var nestedRow = await snapshot.QuerySql(nested, CancellationToken.None).SingleAsync().ConfigureAwait(false);

        const string correlated = "SELECT (SELECT MAX(b.id) FROM numbers b WHERE b.id = a.id) AS peak FROM numbers a WHERE EXISTS (SELECT 1 FROM range(1, 2) t(i) WHERE t.i = a.id)";
        var correlatedRow = await snapshot.QuerySql(correlated, CancellationToken.None).SingleAsync().ConfigureAwait(false);

        const string recursion = "WITH RECURSIVE t(n) AS (SELECT 1 UNION SELECT n + 1 FROM t WHERE n < 5) SELECT MAX(n) AS peak FROM t";
        var last = await snapshot.QuerySql(recursion, CancellationToken.None).SingleAsync().ConfigureAwait(false);

        const string joinQuery = "SELECT a.id FROM numbers AS a JOIN range(2) b(id) ON b.id IS NOT DISTINCT FROM a.id JOIN numbers c ON c.id = a.id WHERE c.id > 0";
        var matched = await snapshot.QuerySql(joinQuery, CancellationToken.None).SingleAsync().ConfigureAwait(false);

        const string windowSql = "SELECT ROW_NUMBER() OVER w AS rn, LAG(i IGNORE NULLS) OVER w AS previous,"
            + " SUM(i) OVER (w ROWS 1 PRECEDING) AS rolling, SUM(i) OVER (w ROWS 1 PRECEDING EXCLUDE CURRENT ROW) AS prior_sum"
            + " FROM range(2) t(i) WINDOW w AS (ORDER BY i) QUALIFY rn = 2";
        var window = await snapshot.QuerySql(windowSql, CancellationToken.None).SingleAsync().ConfigureAwait(false);

        const int expectedPeak = 5;
        return nestedRow["peak"] is 1 && correlatedRow["peak"] is 1 && last["peak"] is expectedPeak && matched["id"] is 1
            && window["previous"] is 0L && window["rolling"] is 1M && window["prior_sum"] is 0M;
    }
}
