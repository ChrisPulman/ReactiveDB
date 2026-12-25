// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies correlated repetition and source positions.</summary>
public sealed class SqlRepeatLateralTests
{
    /// <summary>Restarts ordinality on every input and distinguishes a repeated null from an empty scan.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OuterRows()
    {
        const long second = 2;
        const string quoted = """SELECT * FROM t JOIN LATERAL repeat(t."a"")", 2) r(v) ON TRUE""";
        await Assert.That(SqlLateralSources.Expand(quoted)).IsEqualTo("""SELECT * FROM t JOIN LATERAL (SELECT * FROM repeat(t."a"")", 2) AS __source_labels(v)) AS r ON TRUE""");
        await GroupingAssertions.CheckAsync(
            "SELECT t.k, r.v, r.p FROM (VALUES ('a',2),('b',0),('c',NULL),('d',1)) t(k,n) LEFT JOIN LATERAL repeat(upper(t.k),t.n) WITH ORDINALITY r(v,p) ON TRUE ORDER BY t.k,r.p",
            [["a", "A", 1L], ["a", "A", second], ["b", null, null], ["c", null, null], ["d", "D", 1L]]);
        await GroupingAssertions.CheckAsync(
            "SELECT r.v, r.ordinality FROM (VALUES (NULL,1)) t(k,n), repeat(t.k,t.n) WITH ORDINALITY r(v)",
            [[null, 1L]]);
    }

    /// <summary>Supports implicit dependency and applies the predicate to the generated values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DependentRows()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT t.k, r.v FROM (VALUES ('a',1),('b',2)) t(k,n) JOIN repeat(t.k,t.n) r(v) ON r.v='b'",
            [["b", "b"], ["b", "b"]]);
        await GroupingAssertions.CheckAsync(
            "SELECT r.v FROM (VALUES (0),(1)) t(n), repeat(n,n+1) r(v) ORDER BY r.v",
            [[0], [1], [1]]);
    }
}
