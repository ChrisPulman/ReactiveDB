// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that a collated column of an enclosing query keeps its collation in every part of a subquery.</summary>
public sealed class CollatedCorrelationTests
{
    /// <summary>Two spellings and another word, reused as a derived table.</summary>
    private const string Words = "(SELECT v COLLATE nocase AS v FROM (VALUES ('a'), ('A'), ('b')) t(v)) w";

    /// <summary>One collated spelling, reused as an outer row.</summary>
    private const string One = "(SELECT 1 AS g, 'a' COLLATE nocase AS v) w";

    /// <summary>Joins, sets, grouping, ordering and reshaping use the collation of an outer column.</summary>
    /// <param name="sql">Correlated statement.</param>
    /// <param name="expected">Rendered result.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments($"SELECT (SELECT CASE w.v WHEN 'A' THEN 1 ELSE 0 END) AS k FROM {Words} ORDER BY k", "0; 1; 1")]
    [Arguments($"SELECT (SELECT least(w.v, 'B')) AS k FROM {Words} ORDER BY k", "a; A; b")]
    [Arguments($"SELECT v = 'A', (SELECT max(x) FROM (VALUES (1)) i(x) WHERE i.x = w.g) FROM {One}", "True, 1")]
    [Arguments($"SELECT count(*), (SELECT count(*) FROM (VALUES (1)) i(x) WHERE i.x = 1) FROM {Words} GROUP BY w.v ORDER BY 1", "1, 1; 2, 1")]
    [Arguments($"SELECT (SELECT q.k = 'A' FROM (SELECT w.v AS k) q) FROM {One}", "True")]
    [Arguments($"SELECT (SELECT count(*) FROM (SELECT w.v UNION SELECT 'A') q) FROM {One}", "1")]
    [Arguments($"SELECT (SELECT count(*) FROM (SELECT w.v AS k) q JOIN (SELECT 'A' AS k) r USING (k)) FROM {One}", "1")]
    [Arguments($"SELECT (SELECT count(*) FROM (SELECT w.v AS k) q JOIN (SELECT 'A' AS k) r ON q.k = r.k) FROM {One}", "1")]
    [Arguments($"SELECT (SELECT count(DISTINCT k) FROM (SELECT w.v AS k UNION ALL SELECT 'A') q) FROM {One}", "1")]
    [Arguments($"SELECT (SELECT string_agg(k, ',' ORDER BY k) FROM (SELECT w.v AS k UNION ALL SELECT 'B') q) FROM {One}", "a,B")]
    [Arguments($"SELECT count(*) FROM {Words}, LATERAL (SELECT w.v AS k) q GROUP BY q.k ORDER BY 1", "1; 2")]
    [Arguments($"SELECT (SELECT w.v FROM (VALUES (1)) i(x)) = 'A' FROM {One}", "True")]
    [Arguments($"SELECT ARRAY(SELECT w.v)[1] = 'A' FROM {One}", "True")]
    [Arguments($"SELECT 'A' IN (SELECT w.v FROM (VALUES (1)) i(x)) FROM {One}", "True")]
    [Arguments($"SELECT (SELECT count(*) FROM (SELECT w.v AS k, 1 AS t) l ASOF JOIN (SELECT 'A' AS k, 0 AS t) r ON l.k = r.k AND l.t >= r.t) FROM {One}", "1")]
    [Arguments($"SELECT (SELECT count(*) FROM (SELECT w.v AS k, 1 AS t) l ASOF JOIN (SELECT 'A' AS k, 0 AS t) r USING (k, t)) FROM {One}", "1")]
    [Arguments($"SELECT (SELECT count(*) FROM (SELECT 1 AS t, w.v AS k) l ASOF JOIN (SELECT 1 AS t, 'B' AS k) r ON l.t = r.t AND l.k <= r.k) FROM {One}", "1")]
    [Arguments($"SELECT (SELECT count(*) FROM (SELECT * FROM (SELECT w.v AS k, 1 AS t UNION ALL SELECT 'A', 2) PIVOT (sum(t) FOR t IN (1, 2))) p) FROM {One}", "1")]
    [Arguments($"SELECT (SELECT a FROM (SELECT * FROM (SELECT w.v AS k, 1 AS t UNION ALL SELECT 'A', 5) PIVOT (sum(t) FOR k IN ('A' AS a))) p) FROM {One}", "6")]
    [Arguments($"SELECT (SELECT x = 'A' FROM (SELECT * FROM (SELECT w.v AS k) UNPIVOT (x FOR n IN (k))) p) FROM {One}", "True")]
    [Arguments($"SELECT (SELECT max(k = 'A') FROM (SELECT * FROM (SELECT w.v AS k, 1 AS j) UNPIVOT (x FOR n IN (j))) p) FROM {One}", "True")]
    [Arguments("SELECT (SELECT instr(w.v, 'a')) FROM (VALUES ('ba')) w(v)", "2")]
    [Arguments("SELECT (SELECT [w.v] = ['a']) FROM (VALUES ('a')) w(v)", "True")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SubqueriesKeepCollation(string sql, string expected) => CollationAssertions.CheckAsync(sql, expected);

    /// <summary>Two categories that are equal under the collation of an outer column are ambiguous.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RejectsEqualCategories() => CollationAssertions.RejectAsync(
        $"SELECT (SELECT a FROM (SELECT * FROM (SELECT w.v AS k, 1 AS t) PIVOT (sum(t) FOR k IN ('A' AS a, 'a' AS b))) p) FROM {One}",
        "Repeated PIVOT category.");
}
