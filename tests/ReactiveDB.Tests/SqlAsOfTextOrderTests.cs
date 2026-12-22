// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ASOF matching on collated text ordering keys.</summary>
public sealed class SqlAsOfTextOrderTests
{
    /// <summary>Alias of the matched right value.</summary>
    private const string Match = "matched";

    /// <summary>Derived input with mixed-case keys, a null, and unsorted rows.</summary>
    private const string RightInput = "(SELECT v COLLATE nocase AS v FROM (VALUES ('E'), (NULL), ('B'), ('d')) r(v)) b";

    /// <summary>Finds nearest collated predecessors and successors, including strict and reversed inequalities.</summary>
    /// <param name="condition">The ASOF inequality.</param>
    /// <param name="first">Match for the lowest key.</param>
    /// <param name="second">Match between B and d.</param>
    /// <param name="third">Match for a case-folded equal key.</param>
    /// <param name="fourth">Match for the highest key.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("a.v >= b.v", null, "B", "E", "E")]
    [Arguments("a.v > b.v", null, "B", "d", "E")]
    [Arguments("a.v <= b.v", "B", "d", "E", null)]
    [Arguments("a.v < b.v", "B", "d", null, null)]
    [Arguments("b.v <= a.v", null, "B", "E", "E")]
    [Arguments("b.v < a.v", null, "B", "d", "E")]
    [Arguments("b.v >= a.v", "B", "d", "E", null)]
    [Arguments("b.v > a.v", "B", "d", null, null)]
    public async Task InequalitySelectsNearestCollatedText(string condition, string? first, string? second, string? third, string? fourth)
    {
        var sql = "SELECT a.id, b.v AS matched FROM "
            + "(SELECT id, v COLLATE nocase AS v FROM (VALUES (1, 'a'), (2, 'c'), (3, 'e'), (4, 'z'), (5, NULL)) l(id,v)) a "
            + $"ASOF LEFT JOIN {RightInput} ON {condition} ORDER BY a.id";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        string?[] expected = [first, second, third, fourth, null];
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(rows[index][Match]).IsEqualTo(expected[index]);
        }
    }

    /// <summary>USING applies the collation of the ordering key and preserves unmatched and null probes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task UsingSelectsNearestCollatedPredecessor()
    {
        const string sql = "SELECT a.id, b.v AS matched FROM "
            + "(SELECT id, v COLLATE nocase AS v FROM (VALUES (1, 'a'), (2, 'c'), (3, 'e'), (4, 'z'), (5, NULL)) l(id,v)) a "
            + $"ASOF LEFT JOIN {RightInput} USING (v) ORDER BY a.id";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        string?[] expected = [null, "B", "E", "E", null];
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(rows[index][Match]).IsEqualTo(expected[index]);
        }
    }
}
