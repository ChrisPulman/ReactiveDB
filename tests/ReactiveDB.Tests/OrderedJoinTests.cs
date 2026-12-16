// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ordered join binding, membership and streaming APIs.</summary>
public sealed class OrderedJoinTests
{
    /// <summary>Pair cardinality.</summary>
    private const int Two = 2;

    /// <summary>Rejects clauses that cannot define a nearest match.</summary>
    /// <param name="tail">Join modifier and condition.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ASOF CROSS JOIN range(2) b(y)")]
    [Arguments("ASOF JOIN range(2) b(y) ON x = y")]
    [Arguments("ASOF JOIN range(2) b(y) ON x <> y")]
    [Arguments("ASOF JOIN range(2) b(y) ON x IS DISTINCT FROM y")]
    [Arguments("ASOF JOIN range(2) b(y) ON x < y OR x > y")]
    [Arguments("ASOF JOIN range(2) b(y) ON x < y AND x > y")]
    [Arguments("ASOF JOIN range(2) b(y) ON x + y > y")]
    [Arguments("ASOF JOIN range(2) b(y) ON x > x")]
    [Arguments("ASOF JOIN range(2) b(y) ON x > 1")]
    public async Task RejectsInvalidCondition(string tail)
    {
        var sql = $"SELECT * FROM range(2) a(x) {tail}";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Returns unused duplicates and null times exactly once after the probes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FullJoinPreservesUnusedRows()
    {
        const string sql = "SELECT x, label FROM (VALUES (1), (2), (NULL)) a(x) ASOF FULL OUTER JOIN "
            + "(VALUES (1, 'first'), (1, 'second'), (NULL, 'missing')) b(y, label) ON (x >= y)";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        string?[] labels = ["first", "first", null, "second", "missing"];
        int?[] times = [1, 2, null, null, null];
        await Assert.That(rows.Length).IsEqualTo(labels.Length);
        for (var index = 0; index < labels.Length; index++)
        {
            await Assert.That(rows[index]["label"]).IsEqualTo(labels[index]);
            await Assert.That(rows[index]["x"]).IsEqualTo(times[index]);
        }
    }

    /// <summary>Separates large numeric partitions with colliding decimal hashes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PartitionIdentity()
    {
        const string sql = "SELECT b.v FROM (VALUES (1, 3), (4294967296, 3)) a(k,t) ASOF JOIN "
            + "(VALUES (1, 1, 'low'), (4294967296, 2, 'high')) b(k,t,v) ON (b.k = a.k AND (a.t + a.t) >= b.t)";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0]["v"]).IsEqualTo("low");
        await Assert.That(rows[1]["v"]).IsEqualTo("high");
    }

    /// <summary>Combines positional and ordered joins using an earlier source.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ChainedJoins()
    {
        const string sql = "SELECT a.x, c.z FROM range(2) a(x) POSITIONAL JOIN range(1) b(y) "
            + "ASOF LEFT JOIN range(4) c(z) ON c.z > a.x ORDER BY a.x";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0]["z"]).IsEqualTo(1L);
        await Assert.That(rows[1]["z"]).IsEqualTo((long)Two);
    }

    /// <summary>Filters by the presence of an eligible nearest row.</summary>
    /// <param name="modifier">Join modifier.</param>
    /// <param name="expected">Selected probe.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SEMI", 1L)]
    [Arguments("ANTI", 0L)]
    public async Task Existence(string modifier, long expected)
    {
        var sql = $"SELECT x FROM range(2) a(x) ASOF {modifier} JOIN range(1) b(y) ON x > y";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["x"]).IsEqualTo(expected);
    }

    /// <summary>Returns unused right values after exhausting an empty left input.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RightOnlyStream()
    {
        var left = AsyncEnumerable.Empty<int>();
        var right = new[] { Two, 1 }.ToAsyncEnumerable();
        var values = left.AsOfJoin(
            right,
            static x => (0, x),
            static y => (0, y),
            AsOfMatch.After,
            (static (x, y) => x + y, null, static y => y),
            default,
            CancellationToken.None);
        await Assert.That(await values.FirstAsync()).IsEqualTo(Two);
        var all = await values.ToArrayAsync();
        await Assert.That(all.Length).IsEqualTo(Two);
        await Assert.That(all[0]).IsEqualTo(Two);
        await Assert.That(all[1]).IsEqualTo(1);
    }

    /// <summary>Checks typed joins with distinct enumeration and query cancellation tokens.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FluentJoins()
    {
        using var query = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var left = new[] { 1, Two }.ToAsyncEnumerable();
        var right = new[] { Two }.ToAsyncEnumerable();
        var order = left.AsOfJoin(
            right,
            static value => (0, value),
            static value => (0, value),
            AsOfMatch.AtOrBefore,
            (static (x, y) => x + y, static x => x, null),
            default,
            query.Token);
        var pairs = left.PositionalJoin(right, (static (x, y) => x + y, static x => x, static y => y), query.Token);
        int[] expectedOrder = [1, 4];
        int[] expectedPairs = [3, 2];
        await Assert.That(await order.ToArrayAsync(consumer.Token)).IsEquivalentTo(expectedOrder);
        await Assert.That(await pairs.ToArrayAsync(consumer.Token)).IsEquivalentTo(expectedPairs);
        await Assert.That(await order.ToArrayAsync(consumer.Token)).IsEquivalentTo(expectedOrder);
    }
}
