// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests lateral joins composed with other query sources.</summary>
public sealed class LateralCompositionTests
{
    /// <summary>Pair cardinality.</summary>
    private const int Two = 2;

    /// <summary>Sum of one and two.</summary>
    private const long Three = 3;

    /// <summary>Replay output.</summary>
    private const string Result = "result";

    /// <summary>A lateral operand can see both preceding join aliases.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ChainedJoinCapturesBothInputs()
    {
        const string sql = "SELECT a.i AS first_value, b.j AS second_value, c.k AS total"
            + " FROM range(2) a(i) CROSS JOIN range(2) b(j)"
            + " CROSS JOIN LATERAL (SELECT a.i + b.j AS k) c ORDER BY first_value, second_value";
        long[] expected = [0, 1, 1, 2];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["total"]).IsEqualTo(expected[index]);
        }
    }

    /// <summary>Nested query operands retain the lateral outer scope.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task NestedOperandCapturesPriorAliases()
    {
        const string sql = "SELECT c.k AS total FROM range(1, 2) a(i) CROSS JOIN range(2, 3) b(j)"
            + " CROSS JOIN LATERAL (SELECT q.k FROM (SELECT a.i + b.j AS k) q) c";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["total"]).IsEqualTo(Three);
    }

    /// <summary>A lateral join can use a shared key to match rows.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task LateralJoinWithUsing()
    {
        const string sql = "SELECT a.i AS source_value, b.doubled AS doubled FROM range(3) a(i)"
            + " JOIN LATERAL (SELECT a.i AS i, a.i + a.i AS doubled) b USING (i) ORDER BY source_value";
        long[] expected = [0, 2, 4];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["doubled"]).IsEqualTo(expected[index]);
        }
    }

    /// <summary>A common table expression can feed a lateral operand.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CommonTableExpressionFeedsLateralJoin()
    {
        const string sql = "WITH source AS (SELECT t.i FROM range(2) t(i))"
            + " SELECT a.i AS source_value, b.k AS next_value FROM source a"
            + " CROSS JOIN LATERAL (SELECT a.i + 1 AS k) b ORDER BY source_value";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0]["next_value"]).IsEqualTo(1L);
        await Assert.That(rows[1]["next_value"]).IsEqualTo((long)Two);
    }

    /// <summary>Re-enumeration creates independent lateral evaluation state.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RepeatedEnumeration()
    {
        const string sql = "SELECT b.k AS result FROM range(2) a(i)"
            + " CROSS JOIN LATERAL (SELECT a.i + 1 AS k) b ORDER BY result";
        var query = new Database().Current.QuerySql(sql, CancellationToken.None);
        var first = await query.ToArrayAsync();
        var second = await query.ToArrayAsync();
        await Assert.That(first.Length).IsEqualTo(Two);
        await Assert.That(second.Length).IsEqualTo(first.Length);
        await Assert.That(first[0][Result]).IsEqualTo(1L);
        await Assert.That(first[1][Result]).IsEqualTo((long)Two);
        await Assert.That(second[0][Result]).IsEqualTo(1L);
        await Assert.That(second[1][Result]).IsEqualTo((long)Two);
    }

    /// <summary>An unknown left-side reference is rejected.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task UnknownLeftReference()
    {
        const string sql = "SELECT b.k FROM range(1) a(i) CROSS JOIN LATERAL (SELECT missing.i AS k) b";
        await Assert.That(static async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<ArgumentException>();
    }
}
