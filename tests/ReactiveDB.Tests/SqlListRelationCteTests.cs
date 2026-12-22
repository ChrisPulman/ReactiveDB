// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Exercises list relations inside common table expressions.</summary>
public sealed class SqlListRelationCteTests
{
    /// <summary>The second list element.</summary>
    private const int Two = 2;

    /// <summary>The third list element.</summary>
    private const int Three = 3;

    /// <summary>The second source position.</summary>
    private const long Second = 2;

    /// <summary>The third source position.</summary>
    private const long Third = 3;

    /// <summary>Preserves original positions when a CTE filters an unnested list.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task OrdinalityInCte() =>
        GroupingAssertions.CheckAsync(
            "WITH items AS (SELECT v, p FROM unnest([1,2,3]) WITH ORDINALITY AS u(v,p)) "
            + "SELECT v, p FROM items WHERE v > 1 ORDER BY p DESC",
            [[Three, Third], [Two, Second]]);

    /// <summary>Reads an unnested CTE through a derived subquery and reuses the CTE in a join.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task ReuseThroughSubquery() =>
        GroupingAssertions.CheckAsync(
            "WITH items AS (SELECT v, p FROM unnest([1,2,3]) WITH ORDINALITY AS u(v,p)) "
            + "SELECT a.v, b.p FROM (SELECT v FROM items WHERE v > 1) a "
            + "JOIN items b ON a.v = b.v ORDER BY b.p",
            [[Two, Second], [Three, Third]]);

    /// <summary>Expands each preceding row's list within a CTE and restarts ordinality for each row.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task CorrelatedCommaUnnestInCte() =>
        GroupingAssertions.CheckAsync(
            "WITH items AS (SELECT t.id, u.v, u.p FROM (VALUES (1,[2,3]),(2,[3]),(3,[])) t(id,l), "
            + "unnest(t.l) WITH ORDINALITY AS u(v,p)) SELECT id, v, p FROM items ORDER BY id,p",
            [[1, Two, 1L], [1, Three, Second], [Two, Three, 1L]]);
}
