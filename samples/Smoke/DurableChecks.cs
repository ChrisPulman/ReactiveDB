// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks mutations against recovered data.</summary>
internal static class DurableChecks
{
    /// <summary>Checks sequence allocation and joined writes.</summary>
    /// <param name="recovered">Reopened database.</param>
    /// <param name="expected">Expected change count.</param>
    /// <returns>Whether all checks passed.</returns>
    internal static async Task<bool> VerifyWritesAsync(DatabaseFile recovered, int expected)
    {
        if (!await CheckPlannedQueriesAsync(recovered).ConfigureAwait(false) || !await CheckListsAsync(recovered.Current).ConfigureAwait(false))
        {
            return false;
        }

        const string walk = "WITH RECURSIVE t(id, n) USING KEY (id, max(n)) AS (SELECT 1, 1 UNION "
            + "SELECT d.id, h.n + 1 FROM t d JOIN recurring.t h ON d.id = h.id WHERE d.n < 3) TABLE t";
        var resultRow = await recovered.Current.QuerySql(walk, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        const int finalStep = 3;
        if (resultRow["n"] is not finalStep)
        {
            return false;
        }

        var eventRows = await recovered.ExecuteReturningAsync("INSERT INTO events VALUES (DEFAULT) RETURNING id", CancellationToken.None).ConfigureAwait(false);
        const long secondKey = 2;
        if (eventRows[0]["id"] is not secondKey)
        {
            return false;
        }

        var allocations = await recovered.ExecuteReturningAsync("SELECT nextval('ids') AS id, i FROM range(2) t(i) ORDER BY id DESC", CancellationToken.None).ConfigureAwait(false);
        const long fourthKey = 4;
        if (allocations[0]["id"] is not fourthKey)
        {
            return false;
        }

        const string adjust = "UPDATE details d SET quantity = d.quantity + 1 FROM (VALUES (1)) AS s(code) WHERE d.code = s.code";
        const string remove = "DELETE FROM details d USING (VALUES (1)) AS s(code) WHERE d.code = s.code";
        var changed = await recovered.ExecuteSqlAsync(adjust, CancellationToken.None).ConfigureAwait(false);
        var deleted = await recovered.ExecuteSqlAsync(remove, CancellationToken.None).ConfigureAwait(false);
        const string merge = "MERGE INTO details d USING (VALUES (1)) s(code) USING (code) WHEN NOT MATCHED THEN INSERT (code) VALUES (s.code) RETURNING merge_action, quantity";
        var result = await recovered.ExecuteReturningAsync(merge, CancellationToken.None).ConfigureAwait(false);
        const string amend = "WITH adjustments(code, units) AS (VALUES (1, 7)) UPDATE details d "
            + "SET quantity = (SELECT units FROM adjustments a WHERE a.code = d.code) WHERE d.code IN (SELECT code FROM adjustments) RETURNING quantity";
        var amended = await recovered.ExecuteReturningAsync(amend, CancellationToken.None).ConfigureAwait(false);
        const int units = 7;
        return changed == expected && deleted == expected && result[0]["merge_action"] is "INSERT" && result[0]["quantity"] is 1 && amended[0]["quantity"] is units;
    }

    /// <summary>Checks list ordering, distinct values and unique counts.</summary>
    /// <param name="snapshot">Recovered catalog.</param>
    /// <returns>Whether all list operations produced the expected values.</returns>
    private static async Task<bool> CheckListsAsync(DatabaseSnapshot snapshot)
    {
        const string binary = "SELECT decode(BLOB 'a' || encode('b')) AS message, base64(BLOB '\\xFF') AS encoded";
        var payload = await snapshot.QuerySql(binary, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        if (payload["message"] is not "ab" || payload["encoded"] is not "/w==")
        {
            return false;
        }

        const string arrays = "SELECT CAST(['1','2'] AS INTEGER[2])[1] AS x, TRY_CAST([1] AS INTEGER[2]) AS invalid";
        var point = await snapshot.QuerySql(arrays, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        if (point["x"] is not 1 || point["invalid"] is not null)
        {
            return false;
        }

        const string sql = "SELECT list_sort([3,1,NULL])[1] AS low, list_unique([1,1,NULL]) AS n, list_distinct([1,1])[1] AS v, "
            + "list_reduce(list_filter(list_transform([0,1], lambda x: x + 1), lambda x: x > 1), lambda a, x: a - x, 3) AS folded";
        var row = await snapshot.QuerySql(sql, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        return row["low"] is 1 && row["n"] is 1 && row["v"] is 1 && row["folded"] is 1;
    }

    /// <summary>Exercises grouping sets on SQL and typed inputs.</summary>
    /// <param name="snapshot">Recovered catalog.</param>
    /// <returns>Whether both totals match.</returns>
    private static async Task<bool> CheckGroupsAsync(DatabaseSnapshot snapshot)
    {
        const string sql = "SELECT GROUPING_ID() AS gid, COUNT(*) AS n FROM (VALUES (1, 2), (1, 3)) t(a,b) GROUP BY CUBE(a,b) HAVING GROUPING(a,b) = 3";
        var row = await snapshot.QuerySql(sql, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        Func<int, int>?[] selectors = [static value => value, null];
        var groups = Enumerable.Range(0, selectors.Length).ToAsyncEnumerable().AggregateBySets(selectors, static () => 0, static (n, _) => n + 1, null, CancellationToken.None);
        var total = await groups.LastAsync().ConfigureAwait(false);
        const long grand = 3;
        const string distinct = "SELECT DISTINCT ON (k) v FROM (VALUES (1, 2), (1, 3)) t(k,v) ORDER BY v DESC";
        var best = await snapshot.QuerySql(distinct, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        return best["v"] is (int)grand && row["gid"] is grand && row["n"] is long count && count == total.Value;
    }

    /// <summary>Checks capture aliases and column-wise filters.</summary>
    /// <param name="snapshot">Recovered catalog.</param>
    /// <returns>Whether both minima match.</returns>
    private static async Task<bool> CheckColumnsAsync(DatabaseSnapshot snapshot)
    {
        const string sql = @"SELECT MIN(COLUMNS('^v_(\w+)$')) AS 'low_\1' FROM (VALUES (1,2,3),(2,3,1)) t(id,v_a,v_b) WHERE COLUMNS(* EXCLUDE id) > 0";
        var row = await snapshot.QuerySql(sql, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        const int expected = 2;
        const string lists = "SELECT unnest(l) AS n, generate_subscripts(l,1) AS i FROM (SELECT samples[1] AS l FROM readings) t";
        var last = await snapshot.QuerySql(lists, CancellationToken.None).LastAsync().ConfigureAwait(false);
        int[][] input = [[1, expected]];
        var typed = await input.ToAsyncEnumerable().Unnest(static values => values, CancellationToken.None).LastAsync().ConfigureAwait(false);
        return row["low_a"] is expected && row["low_b"] is 1 && Equals(last["n"], typed.Value) && Equals(last["i"], (long)typed.Position);
    }

    /// <summary>Checks fixed, discovered and typed pivot columns.</summary>
    /// <param name="snapshot">Recovered catalog.</param>
    /// <returns>Whether all three scans agree.</returns>
    private static async Task<bool> CheckPivotAsync(DatabaseSnapshot snapshot)
    {
        const string source = "PIVOT (VALUES ('a', 1), ('a', 1)) t(k,n) ON k";
        var wide = await snapshot.QuerySql($"{source} USING SUM(n)", CancellationToken.None).SingleAsync().ConfigureAwait(false);
        var fixedRow = await snapshot.QuerySql($"{source} IN ('a') USING SUM(n)", CancellationToken.None).SingleAsync().ConfigureAwait(false);
        const int count = 2;
        var stream = Enumerable.Range(0, count).ToAsyncEnumerable().Pivot(static _ => 0, static _ => "a", static () => 0, static (n, _) => n + 1, CancellationToken.None);
        var typed = await stream.SingleAsync().ConfigureAwait(false);
        return await CheckColumnsAsync(snapshot).ConfigureAwait(false) && wide["a"] is decimal total && total == typed.Cells["a"] && Equals(wide["a"], fixedRow["a"]);
    }

    /// <summary>Verifies named measurements in SQL and on a typed stream.</summary>
    /// <param name="snapshot">Recovered catalog.</param>
    /// <returns>Whether both projections agree.</returns>
    private static async Task<bool> CheckUnpivotAsync(DatabaseSnapshot snapshot)
    {
        const string sql = "UNPIVOT (VALUES (1,2)) t(a,b) ON COLUMNS(*)";
        var last = await snapshot.QuerySql(sql, CancellationToken.None).LastAsync().ConfigureAwait(false);
        (string Name, Func<int, int> Read)[] columns = [("a", static n => n), ("b", static n => n + 1)];
        var stream = Enumerable.Range(1, 1).ToAsyncEnumerable().Unpivot(static n => n, columns, false, CancellationToken.None);
        var item = await stream.LastAsync().ConfigureAwait(false);
        return last["name"] is string name && name == item.Name && last["value"] is int value && value == item.Value;
    }

    /// <summary>Expands declared and nested fields from a recovered record.</summary>
    /// <param name="snapshot">Recovered database snapshot.</param>
    /// <returns>Whether both projections preserve the city.</returns>
    private static async Task<bool> CheckPlacesAsync(DatabaseSnapshot snapshot)
    {
        const string nested = "SELECT s.address.* EXCLUDE point FROM (SELECT struct_pack(address := location) AS s FROM places) t";
        var place = await snapshot.QuerySql("SELECT unnest(location) FROM places", CancellationToken.None).SingleAsync().ConfigureAwait(false);
        var address = await snapshot.QuerySql(nested, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        const string conditional = "SELECT unnest(IF(location.city = 'York', location, NULL)) FROM places";
        var selected = await snapshot.QuerySql(conditional, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        return place["city"] is "York" && address["city"] is "York" && address.Count == 1
            && selected["city"] is "York" && selected.Count == place.Count;
    }

    /// <summary>Checks exact indexed candidate counts before the other reopened queries.</summary>
    /// <param name="recovered">Reopened database.</param>
    /// <returns>Whether plan and query results matched.</returns>
    private static async Task<bool> CheckPlannedQueriesAsync(DatabaseFile recovered)
    {
        var plan = recovered.Current.QuerySql("EXPLAIN SELECT code FROM details WHERE code IN (1, 1, -1, NULL) LIMIT 1", CancellationToken.None);
        var candidates = await plan.FirstAsync(static row => row["explain_key"] is "scan_candidate_rows").ConfigureAwait(false);
        return candidates["explain_value"] is "2" && await CheckQueriesAsync(recovered).ConfigureAwait(false);
    }

    /// <summary>Checks nested lookups and ordered joins on a reopened snapshot.</summary>
    /// <param name="recovered">Reopened database.</param>
    /// <returns>Whether query results matched.</returns>
    private static async Task<bool> CheckQueriesAsync(DatabaseFile recovered)
    {
        if (!await CheckPlacesAsync(recovered.Current).ConfigureAwait(false))
        {
            return false;
        }

        if (!await CheckGroupsAsync(recovered.Current).ConfigureAwait(false))
        {
            return false;
        }

        if (!await CheckReshapingAsync(recovered.Current).ConfigureAwait(false))
        {
            return false;
        }

        const string correlated = "SELECT a.i, b.j FROM range(3) a(i) LEFT JOIN range(3) b(j) ON b.j = (SELECT a.i) "
            + "AND EXISTS (SELECT 1 FROM range(1) c(k) WHERE c.k = b.j) ORDER BY i";
        var matches = await recovered.Current.QuerySql(correlated, CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        if (matches[0]["j"] is not 0L || matches[1]["j"] is not null)
        {
            return false;
        }

        const string lateral = "SELECT b.n FROM range(2) a(i) CROSS JOIN LATERAL (SELECT c.j + a.i AS n FROM range(2) c(j) WHERE c.j = a.i) b ORDER BY n";
        var pairs = await recovered.Current.QuerySql(lateral, CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        const long doubled = 2;
        if (pairs[1]["n"] is not doubled)
        {
            return false;
        }

        const string nested = "SELECT (SELECT (SELECT c.k FROM range(4) c(k) WHERE c.k = a.i) FROM range(4) b(j) WHERE b.j = a.i) AS item FROM range(2) a(i)";
        var items = await recovered.Current.QuerySql(nested, CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        if (items[0]["item"] is not 0L || items[1]["item"] is not 1L)
        {
            return false;
        }

        const string ordered = "SELECT a.x, b.y, c.z FROM range(2) a(x) POSITIONAL JOIN range(1) b(y) "
            + "ASOF LEFT JOIN range(4) c(z) ON c.z > a.x ORDER BY a.x";
        var joined = await recovered.Current.QuerySql(ordered, CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        const long nextValue = 2;
        return joined[1]["z"] is nextValue && joined[1]["y"] is null;
    }

    /// <summary>Checks both directions of row and column reshaping.</summary>
    /// <param name="snapshot">Recovered catalog.</param>
    /// <returns>Whether both queries produced the expected output.</returns>
    private static async Task<bool> CheckReshapingAsync(DatabaseSnapshot snapshot) =>
        await CheckPivotAsync(snapshot).ConfigureAwait(false) && await CheckUnpivotAsync(snapshot).ConfigureAwait(false);
}
