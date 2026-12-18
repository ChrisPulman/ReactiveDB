// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks extrema with retained null keys and values.</summary>
public sealed class ArgNullsLastTests
{
    /// <summary>Checks scalar selection and stable null key tails.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullsLast()
    {
        const string source = " FROM (VALUES ('z',NULL),('a',1),(NULL,0),('b',1),('y',NULL)) t(v,k)";
        await GroupingAssertions.CheckAsync($"SELECT arg_min_nulls_last(v,k), arg_max_nulls_last(v,k), arg_min_nulls_last(v,k,5)[4], arg_max_nulls_last(v,k,5)[5]{source}", [[null, "a", "z", "y"]]);
        await GroupingAssertions.CheckAsync("SELECT arg_min_nulls_last(v,k), arg_max_nulls_last(v,k) FROM (VALUES ('a',NULL),('b',NULL)) t(v,k)", [["a", "a"]]);
    }

    /// <summary>Checks filters, windows and invalid arguments.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Contexts()
    {
        await GroupingAssertions.CheckAsync("SELECT arg_min_nulls_last(v,k) FILTER (WHERE k > 0), arg_max_nulls_last(v,k ORDER BY v DESC) FROM (VALUES ('a',1),('b',1)) t(v,k)", [["a", "b"]]);
        await GroupingAssertions.CheckAsync("SELECT arg_min_nulls_last(i,i) OVER (ORDER BY i ROWS BETWEEN CURRENT ROW AND CURRENT ROW) FROM range(1) t(i)", [[0L]]);
        foreach (var sql in new[] { "SELECT arg_min_nulls_last(1)", "SELECT arg_max_nulls_last(1,2,0)", "SELECT arg_min_nulls_last(1,2,NULL)" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
