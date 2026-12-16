// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises ordering and pagination of individual SQL rows.</summary>
public sealed class SqlRowOrderTests
{
    /// <summary>Projected numeric value.</summary>
    private const string ValueName = "Value";

    /// <summary>Second input value.</summary>
    private const int Two = 2;

    /// <summary>Third input value.</summary>
    private const int Three = 3;

    /// <summary>Fourth input value.</summary>
    private const int Four = 4;

    /// <summary>Fifth input value.</summary>
    private const int Five = 5;

    /// <summary>Sixth input value.</summary>
    private const int Six = 6;

    /// <summary>Bindings for independent sort keys and a nullable key.</summary>
    private static readonly IReadOnlyDictionary<string, Func<int, object?>> Columns = new Dictionary<string, Func<int, object?>>
    {
        [ValueName] = static value => value,
        ["Category"] = static value => value <= Three ? "a" : "b",
        ["Score"] = static value => value is Three or Five or Six ? Two : 1,
        ["Optional"] = static value => value is 1 or Five ? null : value,
    };

    /// <summary>Checks independent directions, ordinal keys, ties, null placement, and offset-only paging.</summary>
    /// <param name="sql">Query to execute.</param>
    /// <param name="expected">Values in expected order.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("SELECT Value FROM numbers ORDER BY Category ASC, Score DESC", new[] { Three, 1, Two, Five, Six, Four })]
    [Arguments("SELECT Value FROM numbers ORDER BY Category DESC, Score ASC", new[] { Four, Five, Six, 1, Two, Three })]
    [Arguments("SELECT Category, Score, Value FROM numbers ORDER BY 1 ASC, 2 DESC", new[] { Three, 1, Two, Five, Six, Four })]
    [Arguments("SELECT Category, Score, Value FROM numbers ORDER BY ALL DESC", new[] { Six, Five, Four, Three, Two, 1 })]
    [Arguments("SELECT Value FROM numbers ORDER BY Optional ASC NULLS FIRST", new[] { 1, Five, Two, Three, Four, Six })]
    [Arguments("SELECT Value FROM numbers ORDER BY Optional DESC NULLS FIRST", new[] { 1, Five, Six, Four, Three, Two })]
    [Arguments("SELECT Value FROM numbers ORDER BY Optional ASC NULLS LAST", new[] { Two, Three, Four, Six, 1, Five })]
    [Arguments("SELECT Value FROM numbers ORDER BY Optional DESC NULLS LAST", new[] { Six, Four, Three, Two, 1, Five })]
    [Arguments("SELECT Value FROM numbers ORDER BY Optional ASC", new[] { Two, Three, Four, Six, 1, Five })]
    [Arguments("SELECT Value FROM numbers ORDER BY Optional DESC", new[] { Six, Four, Three, Two, 1, Five })]
    [Arguments("SELECT Value FROM numbers ORDER BY Category DESC, Score ASC LIMIT 2 OFFSET 1", new[] { Five, Six })]
    [Arguments("SELECT Value FROM numbers ORDER BY Score DESC LIMIT 2", new[] { Three, Five })]
    [Arguments("SELECT Value FROM numbers ORDER BY Value LIMIT 1", new[] { 1 })]
    [Arguments("SELECT Value FROM numbers ORDER BY Category ASC, Score DESC OFFSET 2", new[] { Two, Five, Six, Four })]
    public async Task OrdersRows(string sql, int[] expected)
    {
        var rows = await Rows().QuerySql(sql, Columns).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index][ValueName]).IsEqualTo(expected[index]);
        }
    }

    /// <summary>Orders supplementary Unicode scalars after the basic multilingual plane.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task BinaryTextOrdering()
    {
        var columns = new Dictionary<string, Func<int, object?>>
        {
            ["word"] = static value => value switch
            {
                1 => "a\U00010001",
                Two => "a\uE000",
                Three => "a",
                Four => "a\U00010000",
                Five => "a\uFFFF",
                _ => "ab",
            },
        };
        const string query = "SELECT word FROM numbers ORDER BY ALL";
        var rows = await Rows().QuerySql(query, columns).ToArrayAsync();
        string[] expected = ["a", "ab", "a\uE000", "a\uFFFF", "a\U00010000", "a\U00010001"];
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["word"]).IsEqualTo(expected[index]);
        }
    }

    /// <summary>Checks every bounded page against the full stable order.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task BoundedPages()
    {
        const string query = "SELECT Value FROM numbers ORDER BY Optional DESC NULLS FIRST, Score, Category";
        var full = await Rows().QuerySql(query, Columns).ToArrayAsync();
        for (var limit = 1; limit <= Six; limit++)
        {
            for (var offset = 0; offset <= Six; offset++)
            {
                var page = await Rows().QuerySql($"{query} LIMIT {limit} OFFSET {offset}", Columns).ToArrayAsync();
                await Assert.That(page.Length).IsEqualTo(Math.Min(limit, full.Length - offset));
                for (var index = 0; index < page.Length; index++)
                {
                    await Assert.That(page[index][ValueName]).IsEqualTo(full[index + offset][ValueName]);
                }
            }
        }
    }

    /// <summary>Supplies rows in an order that exposes ties and null placement.</summary>
    /// <returns>The input rows.</returns>
    private static async IAsyncEnumerable<int> Rows()
    {
        await Task.CompletedTask;
        yield return Three;
        yield return 1;
        yield return Four;
        yield return Two;
        yield return Five;
        yield return Six;
    }
}
