// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks invalid argument ordering on SQL ranking functions.</summary>
public sealed class OrderedRankErrorsTests
{
    /// <summary>Source and window shared by the invalid ranking calls.</summary>
    private const string QuerySuffix = " OVER (ORDER BY i) AS value FROM range(3) t(i)";

    /// <summary>Rejects malformed or unsupported ordered ranking calls.</summary>
    /// <param name="call">Invalid ranking function invocation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("lag(i, 1, 2, 3 ORDER BY i)")]
    [Arguments("lead(ORDER BY i)")]
    [Arguments("lead(i, -1 ORDER BY i)")]
    [Arguments("rank(1 ORDER BY i)")]
    [Arguments("ntile(ORDER BY i)")]
    [Arguments("rank(ORDER BY missing_key)")]
    [Arguments("rank(ORDER BY i IGNORE NULLS)")]
    [Arguments("rank(ORDER BY i RESPECT NULLS)")]
    [Arguments("dense_rank(ORDER BY i)")]
    [Arguments("rank_dense(ORDER BY i)")]
    public async Task InvalidOrderedRankingThrowsFormatException(string call)
    {
        var sql = $"SELECT {call}{QuerySuffix}";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync())
            .Throws<FormatException>();
    }
}
