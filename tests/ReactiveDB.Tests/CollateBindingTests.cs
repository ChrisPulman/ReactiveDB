// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks explicit text comparison policies and raw projections.</summary>
public sealed class CollateBindingTests
{
    /// <summary>Mapped source text retaining its original spelling.</summary>
    private static readonly string[] Source = ["É"];

    /// <summary>Compares literals on either side and preserves text and null values.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Literals()
    {
        const string literals = "SELECT 'A' COLLATE nocase = 'a', 'a' = 'A' COLLATE nocase, 'A' COLLATE nocase = 'a' COLLATE NOCASE, "
            + "'é' COLLATE noaccent = 'e', 'A' COLLATE binary = 'a', NULL COLLATE nocase = 'a', 'A' COLLATE nocase, NULL COLLATE nocase";
        await GroupingAssertions.CheckAsync(literals, [[true, true, true, true, false, null, "A", null]]);
        const string operators = "SELECT ('A' COLLATE nocase) = 'a', 'B' COLLATE nocase BETWEEN 'a' AND 'c', "
            + "'A' COLLATE nocase IS NOT DISTINCT FROM 'a', NULL COLLATE nocase IS DISTINCT FROM 'a', 'A' COLLATE nocase COLLATE binary = 'a'";
        await GroupingAssertions.CheckAsync(operators, [[true, true, true, true, false]]);
        const string nulls = "SELECT 'a' COLLATE nocase = NULL, NULL = 'a' COLLATE nocase, NULL COLLATE nocase BETWEEN 'a' AND 'z', "
            + "'a' COLLATE nocase BETWEEN NULL AND 'z', 'a' COLLATE nocase BETWEEN 'a' AND NULL, "
            + "'a' COLLATE nocase IS DISTINCT FROM NULL, NULL COLLATE nocase IS DISTINCT FROM NULL";
        await GroupingAssertions.CheckAsync(nulls, [[null, null, null, null, null, true, false]]);
        const string membership = "SELECT 'A' COLLATE nocase IN ('b','a'), 'a' IN ('A' COLLATE nocase), "
            + "'x' COLLATE nocase IN ('b',NULL), NULL COLLATE nocase IN ('a'), 'x' COLLATE nocase IN ('a')";
        await GroupingAssertions.CheckAsync(membership, [[true, true, null, null, false]]);
    }

    /// <summary>Applies explicit policies to mapped columns without modifying returned text.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Columns()
    {
        var columns = new Dictionary<string, Func<string, object?>> { ["v"] = static value => value };
        var rows = await Source.ToAsyncEnumerable().QuerySql("SELECT v COLLATE nocase.noaccent AS raw FROM inputs WHERE v COLLATE nocase.noaccent = 'e'", columns).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["raw"]).IsEqualTo("É");
    }

    /// <summary>Rejects unknown policies, incompatible identities and nontext values.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var sql in new[]
        {
            "SELECT 'a' COLLATE", "SELECT 'a' COLLATE unknown", "SELECT 'a' COLLATE nocase = 'a' COLLATE noaccent", "SELECT 1 COLLATE nocase",
            "SELECT 'a' COLLATE nocase = 1", "SELECT 1 = 'a' COLLATE nocase", "SELECT 'a' COLLATE nocase BETWEEN 'a' COLLATE noaccent AND 'z'",
            "SELECT 'a' COLLATE nocase IS DISTINCT FROM 'a' COLLATE noaccent",
        })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
