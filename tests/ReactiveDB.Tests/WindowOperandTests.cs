// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks independence of computed window columns and hidden operand names.</summary>
public sealed class WindowOperandTests
{
    /// <summary>Indexes a sliding top-k result before returning projected columns.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TopValues()
    {
        const string sql = "SELECT (approx_top_k(v,1) OVER (ORDER BY i ROWS BETWEEN 1 PRECEDING AND CURRENT ROW))[1] AS f "
            + "FROM (VALUES (1,'a'),(2,'b'),(3,'b')) t(i,v) ORDER BY i";
        await GroupingAssertions.CheckAsync(sql, [["a"], ["a"], ["b"]]);
    }

    /// <summary>Computes separate outputs from opposite orderings before sorting and pagination.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SeparateOutputs()
    {
        const string sql = "SELECT row_number() OVER (ORDER BY i) + 1 AS forward_rank, "
            + "row_number() OVER (ORDER BY i DESC) + 1 AS backward_rank "
            + "FROM range(3) t(i) ORDER BY forward_rank LIMIT 2";
        const long two = 2;
        const long three = 3;
        const long four = 4;
        await GroupingAssertions.CheckAsync(sql, [[two, four], [three, three]]);
    }

    /// <summary>Skips quoted placeholder text and apparent calls inside escaped literals.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LiteralProtection()
    {
        const string sql = "SELECT coalesce(lag('ok') OVER (ORDER BY i), '$2147483647$') AS prior, "
            + "'it''s rank() OVER ()' AS label FROM range(2) t(i) ORDER BY i";
        const string label = "it's rank() OVER ()";
        await GroupingAssertions.CheckAsync(sql, [["$2147483647$", label], ["ok", label]]);
    }

    /// <summary>A mapped column can already own a candidate operand name.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MappedNames()
    {
        var columns = new Dictionary<string, Func<int, object?>> { ["i"] = static value => value, ["$2147483647$"] = static value => value };

        const string sql = "SELECT i + row_number() OVER (ORDER BY i) AS a, i - rank() OVER (ORDER BY i) AS b FROM input";
        var row = await AsyncEnumerable.Range(1, 1).QuerySql(sql, columns, CancellationToken.None).SingleAsync();
        const long two = 2;
        await Assert.That(row["a"]).IsEqualTo(two);
        await Assert.That(row["b"]).IsEqualTo(0L);
    }

    /// <summary>Checks a window result followed by a scalar calculation without an outer parenthesis.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TrailingScalar()
    {
        const string sql = "SELECT row_number() OVER (ORDER BY i) + abs(-1) AS shifted FROM range(1) t(i)";
        const long two = 2;
        await GroupingAssertions.CheckAsync(sql, [[two]]);
    }
}
