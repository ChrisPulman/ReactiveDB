// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Exercises enclosing scope references in aggregate-local ordering.</summary>
public sealed class OrderedOuterTests
{
    /// <summary>Outer target rows in ascending order.</summary>
    private const string Targets = "FROM (VALUES (0),(4)) o(target) ORDER BY target";

    /// <summary>Last candidate position.</summary>
    private const int Four = 4;

    /// <summary>Magnitude used to distinguish floating-point accumulation order.</summary>
    private const double Large = 1e308;

    /// <summary>Number of weighted inputs.</summary>
    private const double Three = 3;

    /// <summary>Breaks equal distances by the smaller candidate.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NearestCandidate()
    {
        const int target = 3;
        const int other = 8;
        const int last = 9;
        await GroupingAssertions.CheckAsync(
            "SELECT target, (SELECT first(candidate ORDER BY abs(candidate - target), candidate) "
            + "FROM (VALUES (1), (5), (9)) c(candidate)) AS nearest FROM (VALUES (3), (8)) t(target) ORDER BY target",
            [[target, 1], [other, last]]);
    }

    /// <summary>Orders an endpoint separately for each enclosing row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task FirstUsesOuterAndLocalColumns() =>
        GroupingAssertions.CheckAsync(
            $"SELECT o.target, (SELECT FIRST(t.label ORDER BY ABS(t.k - target)) FROM (VALUES ('a',0),('b',2),('c',4)) t(label,k)) AS chosen {Targets}",
            [[0, "a"], [Four, "c"]]);

    /// <summary>Uses the correlated sort expression to break tied extrema.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task ArgMaxTieUsesOuterAndLocalColumns() =>
        GroupingAssertions.CheckAsync(
            $"SELECT o.target, (SELECT ARG_MAX(t.label,t.score ORDER BY ABS(t.k - target)) FROM (VALUES ('a',9,0),('b',9,2),('c',9,4)) t(label,score,k)) AS chosen {Targets}",
            [[0, "a"], [Four, "c"]]);

    /// <summary>Reorders all concatenated values for each enclosing row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task StringAggregateUsesOuterAndLocalColumns() =>
        GroupingAssertions.CheckAsync(
            $"SELECT o.target, (SELECT STRING_AGG(t.label, ',' ORDER BY ABS(t.k - target)) FROM (VALUES ('a',0),('b',2),('c',4)) t(label,k)) AS labels {Targets}",
            [[0, "a,b,c"], [Four, "c,b,a"]]);

    /// <summary>Changes floating-point accumulation order using an enclosing value.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task WeightedAverageUsesOuterAndLocalColumns() =>
        GroupingAssertions.CheckAsync(
            "SELECT o.flip, (SELECT WEIGHTED_AVG(t.v,t.w ORDER BY t.k * (1 - 2 * flip)) "
            + "FROM (VALUES (CAST('-1e308' AS DOUBLE),1,0),(CAST('1e308' AS DOUBLE),1,1),"
            + "(CAST('1e308' AS DOUBLE),1,2)) t(v,w,k)) AS result "
            + "FROM (VALUES (0),(1)) o(flip) ORDER BY flip", [[0, Large / Three], [1, double.PositiveInfinity]]);

    /// <summary>Uses the nearer enclosing alias when it shadows the grandparent.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task NearestScopeShadowsGrandparent() =>
        GroupingAssertions.CheckAsync(
            "SELECT (SELECT (SELECT FIRST(t.label ORDER BY ABS(t.k - target)) "
            + "FROM (VALUES ('a',0),('b',2),('c',4)) t(label,k)) "
            + "FROM (VALUES (4)) o(target)) AS chosen FROM (VALUES (0)) o(target)", [["c"]]);

    /// <summary>Rejects missing columns in local and enclosing ordering scopes.</summary>
    /// <param name="key">Invalid order expression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("t.missing + o.target")]
    [Arguments("t.k + o.missing")]
    public async Task UnknownOrderingReference(string key)
    {
        var sql = $"SELECT (SELECT FIRST(t.label ORDER BY {key}) FROM (VALUES ('a',0)) t(label,k)) FROM (VALUES (1)) o(target)";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<ArgumentException>();
    }

    /// <summary>A shadowed alias cannot fall back to the grandparent's column.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ShadowedColumnIsNotVisible()
    {
        const string sql = "SELECT (SELECT (SELECT FIRST(t.k ORDER BY t.k + o.target) FROM (VALUES (1)) t(k)) "
            + "FROM (VALUES (2)) o(other)) FROM (VALUES (0)) o(target)";
        await Assert.That(static async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<ArgumentException>();
    }

    /// <summary>Rejects distinct ordering by a correlated expression that differs from the argument.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DistinctRejectsOuterOrderExpression()
    {
        const string sql = "SELECT (SELECT FIRST(DISTINCT t.k ORDER BY t.k + o.target) "
            + "FROM (VALUES (1),(1)) t(k)) FROM (VALUES (1)) o(target)";
        await Assert.That(static async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
