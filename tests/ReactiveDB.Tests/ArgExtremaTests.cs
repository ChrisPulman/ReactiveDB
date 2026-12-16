// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks associated values selected at extrema.</summary>
public sealed class ArgExtremaTests
{
    /// <summary>Checks aliases, ties, nulls, filters and distinct pairs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Grouped()
    {
        const string source = " FROM (VALUES ('a',2),('b',1),('c',3),(NULL,0),('b',1)) t(label,n)";
        const string select = "SELECT arg_min(label,n), argmin(label,n), min_by(label,n), "
            + "arg_max(label,n), argmax(label,n), max_by(label,n), "
            + "arg_min_null(label,n), arg_max_null(label,n), "
            + "arg_min(label,n) FILTER (WHERE n > 1), arg_min(DISTINCT label,n)";
        await GroupingAssertions.CheckAsync(select + source, [["b", "b", "b", "c", "c", "c", null, "c", "a", "b"]]);
        await GroupingAssertions.CheckAsync("SELECT arg_min(v,n), arg_max_null(v,n) FROM (VALUES (NULL,NULL)) t(v,n)", [[null, null]]);
    }

    /// <summary>Orders tie candidates and retains multiple associated values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TopAndOrdering()
    {
        const string source = " FROM (VALUES ('a',1),('b',1),('c',2)) t(label,n)";
        const string sql = "SELECT arg_min(label,n ORDER BY label DESC), arg_max(label,n ORDER BY label DESC), "
            + "arg_min(label,n,2)[1], arg_min(label,n,2)[2], arg_max(label,n,2)[1], arg_max(label,n,2)[2]";
        await GroupingAssertions.CheckAsync(sql + source, [["b", "c", "a", "b", "c", "a"]]);
        const string equal = "SELECT arg_min(label,n ORDER BY n,label) FROM (VALUES ('a',1),('a',1),('b',1)) t(label,n)";
        await GroupingAssertions.CheckAsync(equal, [["a"]]);
        const string ranked = "SELECT arg_max(label,n,3 ORDER BY label)[1], arg_max(label,n,3 ORDER BY label)[2], "
            + "arg_max(label,n,3 ORDER BY label)[3] FROM (VALUES ('b',2),('a',2),('c',1),('d',4),('e',0)) t(label,n)";
        await GroupingAssertions.CheckAsync(ranked, [["d", "a", "b"]]);
        const string middle = "SELECT arg_min(v,v,4)[3], arg_min(v,v,4)[4] FROM (VALUES ('a'),('d'),('c'),('b')) t(v)";
        await GroupingAssertions.CheckAsync(middle, [["c", "d"]]);
    }

    /// <summary>Checks a sliding frame and an excluded current row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Windows()
    {
        const long two = 2;
        const long three = 3;
        const string sql = "SELECT arg_max(i,i) OVER (ORDER BY i ROWS BETWEEN 1 PRECEDING AND CURRENT ROW), "
            + "arg_min(i,i) OVER (ORDER BY i ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW EXCLUDE CURRENT ROW) FROM range(1,4) t(i)";
        await GroupingAssertions.CheckAsync(sql, [[1L, null], [two, 1L], [three, 1L]]);
    }

    /// <summary>Rejects malformed calls and invalid limits.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var sql in new[] { "SELECT arg_min(1)", "SELECT arg_max(1,2,0)", "SELECT arg_min(1,2,-1)", "SELECT arg_max_null(1,2,3)" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
