// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Percentage pagination across completed SQL stages.</summary>
public sealed class PercentLimitTests
{
    /// <summary>Uses full result cardinality and truncates fractional row counts.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Pages()
    {
        const string completeSql = "SELECT i FROM range(4) t(i) LIMIT 75%";
        const int completeCount = 3;
        var partial = new Database().Current.QuerySql(completeSql, CancellationToken.None);
        await using (var first = partial.GetAsyncEnumerator())
        {
            await Assert.That(await first.MoveNextAsync()).IsTrue();
        }

        using var queryCancellation = new CancellationTokenSource();
        using var readerCancellation = new CancellationTokenSource();
        var linked = new Database().Current.QuerySql(completeSql, queryCancellation.Token);
        await Assert.That(await linked.CountAsync(readerCancellation.Token)).IsEqualTo(completeCount);

        using var cancellation = new CancellationTokenSource();
        var page = new Database().Current.QuerySql(completeSql, cancellation.Token);
        await using (var cursor = page.GetAsyncEnumerator())
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await cancellation.CancelAsync();
            await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
        }

        const long two = 2;
        const long three = 3;
        const long four = 4;
        await GroupingAssertions.CheckAsync("SELECT unnest([1,2,3,4]) AS n LIMIT 50%", [[1], [(int)two]]);
        await GroupingAssertions.CheckAsync("SELECT i FROM range(5) t(i) LIMIT 50% OFFSET 1", [[1L], [two]]);
        await GroupingAssertions.CheckAsync("SELECT i FROM range(5) t(i) ORDER BY i DESC LIMIT 50.5 % OFFSET 1", [[three], [two]]);
        await GroupingAssertions.CheckAsync("SELECT i FROM range(5) t(i) LIMIT .5%", []);
        await GroupingAssertions.CheckAsync("SELECT i FROM range(0) t(i) LIMIT 100%", []);
        await GroupingAssertions.CheckAsync("SELECT i FROM range(5) t(i) LIMIT 0%", []);
        await GroupingAssertions.CheckAsync("SELECT i FROM range(3) t(i) LIMIT 100% OFFSET 2", [[two]]);
        await GroupingAssertions.CheckAsync("SELECT i FROM range(3) t(i) LIMIT 100% OFFSET 9", []);
        await GroupingAssertions.CheckAsync("SELECT DISTINCT i%2 AS k FROM range(6) t(i) ORDER BY k LIMIT 50%", [[0L]]);
        await GroupingAssertions.CheckAsync("SELECT i%2 AS k,count(*) AS n FROM range(6) t(i) GROUP BY i%2 ORDER BY k LIMIT 50%", [[0L, three]]);
        await GroupingAssertions.CheckAsync("SELECT row_number() OVER (ORDER BY i) AS n FROM range(4) t(i) ORDER BY n DESC LIMIT 50%", [[four], [three]]);
        await GroupingAssertions.CheckAsync("SELECT 1 AS n UNION SELECT 2 AS n ORDER BY n LIMIT 50%", [[1]]);
        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT i FROM range(3) t(i) LIMIT 101%", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
