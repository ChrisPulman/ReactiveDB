// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Exercises lexical correlation in individual SQL set-operation arms.</summary>
public sealed class SetOuterTests
{
    /// <summary>Rows tested against the correlated set.</summary>
    private const string Outer = "SELECT o.n FROM (VALUES (1),(2),(3)) o(n) WHERE o.n IN ";

    /// <summary>Second input value.</summary>
    private const int Two = 2;

    /// <summary>Third input value.</summary>
    private const int Three = 3;

    /// <summary>Reevaluates expression cells when an outer row changes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DependentValues()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT (VALUES (o.n + 1) UNION ALL VALUES (0) ORDER BY col0 DESC LIMIT 1) AS v FROM (VALUES (1),(2)) o(n)",
            [[Two], [Three]]);
        await GroupingAssertions.CheckAsync(
            "SELECT n FROM (VALUES (1),(2),(3)) o(n) WHERE n IN (VALUES (n + 1),(n),(0) EXCEPT SELECT 2) ORDER BY n",
            [[1], [Three]]);
        await GroupingAssertions.CheckAsync(
            "SELECT (VALUES (n + 1) INTERSECT SELECT 2) AS v FROM (VALUES (1),(2)) o(n)",
            [[Two], [null]]);
    }

    /// <summary>Combines captured and literal cells in lateral rows and nested lists.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LateralValues()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT o.n, t.a, t.b FROM (VALUES (1),(2)) o(n) CROSS JOIN LATERAL (VALUES (o.n + 1, 1), (n, 2)) t(a,b) ORDER BY n, b",
            [[1, Two, 1], [1, 1, Two], [Two, Three, 1], [Two, Two, Two]]);
        await GroupingAssertions.CheckAsync(
            "SELECT (SELECT v[1] FROM (VALUES ([n, 0])) t(v)) AS item FROM (VALUES (1),(2)) o(n)",
            [[1], [Two]]);
    }

    /// <summary>Both UNION ALL arms filter against the current enclosing row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task CorrelatedUnionAll() =>
        GroupingAssertions.CheckAsync(
            $"{Outer}(SELECT l.v FROM (VALUES (1)) l(v) WHERE l.v = o.n UNION ALL SELECT r.v FROM (VALUES (2)) r(v) WHERE r.v = o.n) ORDER BY n",
            [[1], [Two]]);

    /// <summary>INTERSECT evaluates both arms in the current outer scope.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task CorrelatedIntersect() =>
        GroupingAssertions.CheckAsync(
            $"{Outer}(SELECT l.v FROM (VALUES (1),(2)) l(v) WHERE l.v = o.n INTERSECT SELECT r.v FROM (VALUES (2),(3)) r(v) WHERE r.v = o.n) ORDER BY n",
            [[Two]]);

    /// <summary>EXCEPT removes matching rows for each enclosing row independently.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task CorrelatedExcept() =>
        GroupingAssertions.CheckAsync(
            $"{Outer}(SELECT l.v FROM (VALUES (1),(2)) l(v) WHERE l.v = o.n EXCEPT SELECT r.v FROM (VALUES (2),(3)) r(v) WHERE r.v = o.n) ORDER BY n",
            [[1]]);

    /// <summary>A local name in the left arm does not hide the outer name in the right arm.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task LeftLocalRightOuter() =>
        GroupingAssertions.CheckAsync(
            $"{Outer}(SELECT n FROM (VALUES (1)) t(n) UNION ALL SELECT n FROM (VALUES (0)) t(x)) ORDER BY n",
            [[1], [Two], [Three]]);

    /// <summary>A local name in the right arm does not hide the outer name in the left arm.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task LeftOuterRightLocal() =>
        GroupingAssertions.CheckAsync(
            $"{Outer}(SELECT n FROM (VALUES (0)) t(x) UNION ALL SELECT n FROM (VALUES (1)) t(n)) ORDER BY n",
            [[1], [Two], [Three]]);

    /// <summary>Each arm can contain a scalar subquery referring to the shared enclosing row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task NestedScalarsInBothArms() =>
        GroupingAssertions.CheckAsync(
            $"{Outer}(SELECT (SELECT o.n) FROM (VALUES (0)) l(v) WHERE o.n = 1 UNION ALL SELECT (SELECT o.n) FROM (VALUES (0)) r(v) WHERE o.n = 2) ORDER BY n",
            [[1], [Two]]);

    /// <summary>Rejects unresolved names in either operand.</summary>
    /// <param name="arms">Set operands containing an invalid name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT l.missing FROM (VALUES (1)) l(v) UNION ALL SELECT o.n")]
    [Arguments("SELECT o.n UNION ALL SELECT r.missing FROM (VALUES (1)) r(v)")]
    [Arguments("SELECT o.missing INTERSECT SELECT o.n")]
    [Arguments("SELECT o.n EXCEPT SELECT o.missing")]
    [Arguments("VALUES (missing) UNION ALL SELECT o.n")]
    public async Task UnknownReference(string arms)
    {
        var sql = $"SELECT o.n FROM (VALUES (1)) o(n) WHERE o.n IN ({arms})";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<ArgumentException>();
    }
}
