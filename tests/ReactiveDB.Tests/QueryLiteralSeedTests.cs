// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks literal recursive anchor metadata and recursive numeric promotion.</summary>
public sealed class QueryLiteralSeedTests
{
    /// <summary>Literal anchors retain positional declarations including untyped null.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LiteralSeedRetainsTypes()
    {
        var seed = SqlConstants.Seed("SELECT 1, NULL", "i,n");
        await Assert.That(seed.HasValue).IsTrue();
        await Assert.That(seed!.Value.Origin!.CastTypes![0]).IsEqualTo("INTEGER");
        await Assert.That(seed.Value.Origin!.CastTypes![1]).IsEqualTo("NULL");
    }

    /// <summary>Literal-only INTEGER anchors promote to BIGINT across recursive rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RecursiveLiteralAnchorPromotesToBigint()
    {
        const long first = 1L;
        const long second = 2L;
        const string sql = "WITH RECURSIVE r(i) AS (SELECT 1 UNION ALL SELECT CAST(i + 1 AS BIGINT) FROM r WHERE i < 2) SELECT i FROM r ORDER BY i";
        await GroupingAssertions.CheckAsync(sql, [[first], [second]]);
    }
}
