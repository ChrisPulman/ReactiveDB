// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks hidden source keys for window output sorting.</summary>
public sealed class WindowSourceOrderTests
{
    /// <summary>Orders window results by hidden keys without exposing them.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Hidden()
    {
        const long two = 2;
        const long three = 3;
        await GroupingAssertions.CheckAsync("SELECT row_number() OVER (ORDER BY i) AS n FROM range(3) t(i) ORDER BY i DESC", [[three], [two], [1L]]);
        await GroupingAssertions.CheckAsync("SELECT row_number() OVER (ORDER BY i) AS n FROM range(3) t(i) ORDER BY t.i DESC LIMIT 1 OFFSET 1", [[two]]);
        await GroupingAssertions.CheckAsync(
            "SELECT row_number() OVER (ORDER BY i) AS n, i%2 AS k FROM range(3) t(i) ORDER BY k,i DESC",
            [[three, 0L], [1L, 0L], [two, 1L]]);
        await GroupingAssertions.CheckAsync(
            "SELECT row_number() OVER (ORDER BY i DESC) AS i FROM range(3) t(i) ORDER BY i DESC",
            [[three], [two], [1L]]);
        await GroupingAssertions.CheckAsync(
            "SELECT row_number() OVER (ORDER BY i) AS n FROM range(3) t(i) QUALIFY n>1 ORDER BY i DESC",
            [[three], [two]]);
        await GroupingAssertions.CheckAsync("SELECT row_number() OVER () AS n FROM (VALUES (1),(1)) t(i) ORDER BY i", [[1L], [two]]);
        await GroupingAssertions.CheckAsync("SELECT row_number() OVER () AS n FROM range(0) t(i) ORDER BY i", []);
    }

    /// <summary>Rejects hidden DISTINCT ordering and invalid source names.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        await Assert.That(static async () => await new Database().Current.QuerySql(
            "SELECT DISTINCT row_number() OVER () AS n FROM range(3) t(i) ORDER BY i",
            CancellationToken.None).SingleAsync()).Throws<FormatException>();
        await Assert.That(static async () => await new Database().Current.QuerySql(
            "SELECT row_number() OVER () AS n FROM range(3) t(i) ORDER BY missing",
            CancellationToken.None).SingleAsync()).Throws<FormatException>();
    }
}
