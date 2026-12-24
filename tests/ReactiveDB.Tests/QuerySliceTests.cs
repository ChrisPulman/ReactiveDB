// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks query slice count boundaries and diagnostics.</summary>
public sealed class QuerySliceTests
{
    /// <summary>Rejects fractional, negative, oversized and malformed row counts.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidCounts()
    {
        var snapshot = new Database().Current;
        string[] suffixes =
        [
            "LIMIT 100.000000000000000000000000000001%",
            "LIMIT -1", "LIMIT 1.5", "LIMIT 2147483648", "LIMIT 999999999999999999999999999999",
            "OFFSET -1", "OFFSET 1.5", "OFFSET 2147483648", "OFFSET 999999999999999999999999999999",
            "FETCH FIRST -1 ROW ONLY", "FETCH FIRST 1.5 ROW ONLY", "FETCH FIRST 2147483648 ROWS ONLY",
            "FETCH NEXT 999999999999999999999999999999 ROWS ONLY", "LIMIT 999999999999999999999999999999%",
        ];
        foreach (var suffix in suffixes)
        {
            await Assert.That(async () => await snapshot.QuerySql($"SELECT i FROM range(2) t(i) {suffix}", CancellationToken.None).ToArrayAsync())
                .Throws<FormatException>();
        }
    }

    /// <summary>Accepts maximum supported counts and validates expressions even for zero rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BoundsAndZeroLimit()
    {
        await GroupingAssertions.CheckAsync("SELECT i FROM range(2) t(i) LIMIT 99.999999999999999999999999999999%", [[0L]]);
        await GroupingAssertions.CheckAsync("SELECT i FROM range(2) t(i) LIMIT 100.000%", [[0L], [1L]]);
        await GroupingAssertions.CheckAsync("SELECT i FROM range(2) t(i) LIMIT 2147483647", [[0L], [1L]]);
        await GroupingAssertions.CheckAsync("SELECT i FROM range(2) t(i) OFFSET 2147483647", []);
        await GroupingAssertions.CheckAsync("SELECT i FROM range(2) t(i) FETCH FIRST 2147483647 ROWS ONLY", [[0L], [1L]]);
        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT missing FROM range(2) t(i) LIMIT 0", CancellationToken.None).ToArrayAsync())
            .Throws<ArgumentException>();
    }
}
