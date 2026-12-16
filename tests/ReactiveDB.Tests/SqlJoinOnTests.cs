// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests SQL joins with qualified predicates and nullable inputs.</summary>
public sealed class SqlJoinOnTests
{
    /// <summary>Left output name.</summary>
    private const string LeftId = "left_id";

    /// <summary>Right output name.</summary>
    private const string RightId = "right_id";

    /// <summary>Expected left values for an inner match.</summary>
    private static readonly int?[] MatchLeft = [2];

    /// <summary>Expected right values for an inner match.</summary>
    private static readonly int?[] MatchRight = [2];

    /// <summary>Expected left values for a left join.</summary>
    private static readonly int?[] LeftLeft = [1, 2, null];

    /// <summary>Expected right values for a left join.</summary>
    private static readonly int?[] LeftRight = [null, 2, null];

    /// <summary>Expected left values for a right join.</summary>
    private static readonly int?[] RightLeft = [2, null, null];

    /// <summary>Expected right values for a right join.</summary>
    private static readonly int?[] RightRight = [2, 3, null];

    /// <summary>Expected left values for a full join.</summary>
    private static readonly int?[] FullLeft = [1, 2, null, null, null];

    /// <summary>Expected right values for a full join.</summary>
    private static readonly int?[] FullRight = [null, 2, 3, null, null];

    /// <summary>Checks SQL equality and preservation of unmatched null keys.</summary>
    /// <param name="kind">Join kind.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("INNER")]
    [Arguments("LEFT")]
    [Arguments("RIGHT")]
    [Arguments("FULL")]
    public async Task EqualityAndOuterRows(string kind)
    {
        var (left, right) = kind switch
        {
            "LEFT" => (LeftLeft, LeftRight),
            "RIGHT" => (RightLeft, RightRight),
            "FULL" => (FullLeft, FullRight),
            _ => (MatchLeft, MatchRight),
        };
        var sql = "SELECT l.id AS left_id, r.id AS right_id"
            + $" FROM (VALUES (1), (2), (NULL)) AS l(id) {kind} JOIN (VALUES (2), (3), (NULL)) AS r(id) ON l.id = r.id"
            + " ORDER BY left_id NULLS LAST, right_id NULLS LAST";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(left.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index][LeftId]).IsEqualTo(left[index]);
            await Assert.That(rows[index][RightId]).IsEqualTo(right[index]);
        }
    }

    /// <summary>Combines inequality and additional predicates within the join condition.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CompoundInequalityPredicate()
    {
        const string sql = "SELECT l.id AS left_id, r.id AS right_id FROM (VALUES (1), (2), (3)) l(id)"
            + " JOIN (VALUES (2), (3), (4)) r(id) ON l.id < r.id AND r.id <= l.id + 1 ORDER BY left_id";
        int[] expectedLeft = [1, 2, 3];
        int[] expectedRight = [2, 3, 4];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expectedLeft.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index][LeftId]).IsEqualTo(expectedLeft[index]);
            await Assert.That(rows[index][RightId]).IsEqualTo(expectedRight[index]);
        }
    }

    /// <summary>Returns each left row once for semi and anti joins.</summary>
    /// <param name="kind">Join kind.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("SEMI")]
    [Arguments("ANTI")]
    public async Task SemiAndAntiJoinFilterLeftRows(string kind)
    {
        var expected = kind == "SEMI" ? MatchLeft : [1, null];
        var sql = $"SELECT l.id AS left_id FROM (VALUES (1), (2), (NULL)) l(id) {kind} JOIN (VALUES (2), (2), (NULL)) r(id) ON l.id = r.id ORDER BY left_id NULLS LAST";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index][LeftId]).IsEqualTo(expected[index]);
        }
    }

    /// <summary>Cross joins retain every pair, including null values.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CrossJoinProducesCartesianProduct()
    {
        const string sql = "SELECT l.id AS left_id, r.id AS right_id FROM (VALUES (1), (NULL)) l(id)"
            + " CROSS JOIN (VALUES (2), (3)) r(id) ORDER BY left_id NULLS LAST, right_id";
        int?[] expectedLeft = [1, 1, null, null];
        int?[] expectedRight = [2, 3, 2, 3];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expectedLeft.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index][LeftId]).IsEqualTo(expectedLeft[index]);
            await Assert.That(rows[index][RightId]).IsEqualTo(expectedRight[index]);
        }
    }
}
