// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies inferred correlation through nested temporal series queries.</summary>
public sealed class SqlInferredSeriesNestedTests
{
    /// <summary>Two matching dates.</summary>
    private const long Two = 2L;

    /// <summary>Second outer row identifier.</summary>
    private const int SecondId = 2;

    /// <summary>Three matching dates.</summary>
    private const long Three = 3L;

    /// <summary>Outer rows supply date bounds and intervals to a filtered nested scan.</summary>
    /// <param name="arguments">Qualified or bare outer column references.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("t.a,t.b,t.s")]
    [Arguments("a,b,s")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FilteredNestedSeries(string arguments) =>
        GroupingAssertions.CheckAsync(
            "SELECT t.id,q.i"
            + " FROM (VALUES (1,DATE '2024-01-01',DATE '2024-01-04',INTERVAL 1 DAY)"
            + ",(2,DATE '2024-02-01',DATE '2024-02-04',INTERVAL 1 DAY)) t(id,a,b,s)"
            + $" CROSS JOIN (SELECT i FROM range({arguments}) g(i) WHERE i > t.a) q ORDER BY t.id,q.i",
            [
                [1, DateTime.Parse("2024-01-02", System.Globalization.CultureInfo.InvariantCulture)],
                [1, DateTime.Parse("2024-01-03", System.Globalization.CultureInfo.InvariantCulture)],
                [SecondId, DateTime.Parse("2024-02-02", System.Globalization.CultureInfo.InvariantCulture)],
                [SecondId, DateTime.Parse("2024-02-03", System.Globalization.CultureInfo.InvariantCulture)],
            ]);

    /// <summary>Aggregates are evaluated for each outer temporal interval.</summary>
    /// <param name="arguments">Qualified or bare outer column references.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("t.a,t.b,t.s")]
    [Arguments("a,b,s")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task AggregatedNestedSeries(string arguments) =>
        GroupingAssertions.CheckAsync(
            "SELECT t.id,q.n"
            + " FROM (VALUES (1,DATE '2024-01-01',DATE '2024-01-04',INTERVAL 1 DAY)"
            + ",(2,DATE '2024-02-01',DATE '2024-02-05',INTERVAL 1 DAY)) t(id,a,b,s)"
            + $" CROSS JOIN (SELECT COUNT(*) AS n FROM range({arguments}) g(i) WHERE i > t.a) q ORDER BY t.id",
            [[1, Two], [SecondId, Three]]);

    /// <summary>A common table expression supplies the outer relation for a nested scan.</summary>
    /// <param name="arguments">Qualified or bare outer column references.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("t.a,t.b,t.s")]
    [Arguments("a,b,s")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CommonTableOuterRelation(string arguments) =>
        GroupingAssertions.CheckAsync(
            "WITH bounds AS (SELECT *"
            + " FROM (VALUES (1,DATE '2024-01-01',DATE '2024-01-03',INTERVAL 1 DAY)"
            + ",(2,DATE '2024-02-01',DATE '2024-02-04',INTERVAL 1 DAY)) v(id,a,b,s))"
            + " SELECT t.id,q.n FROM bounds t"
            + $" CROSS JOIN (SELECT COUNT(*) AS n FROM range({arguments}) g(i)) q ORDER BY t.id",
            [[1, Two], [SecondId, Three]]);
}
