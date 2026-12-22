// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Checks comma joins with correlated list relations.</summary>
public sealed class SqlListRelationCommaTests
{
    /// <summary>Second source identifier.</summary>
    private const int Second = 2;

    /// <summary>First list element.</summary>
    private const int Ten = 10;

    /// <summary>Second list element.</summary>
    private const int Twenty = 20;

    /// <summary>Element in the second nonempty list.</summary>
    private const int Thirty = 30;

    /// <summary>Second position in a list.</summary>
    private const long SecondPosition = 2;

    /// <summary>Implicitly lateral unnest restarts ordinality for each source row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task ImplicitLateralOrdinality() => GroupingAssertions.CheckAsync(
        "SELECT t.id, u.item, u.pos FROM (VALUES (1,[10,20]),(2,[30,NULL]),(3,[]),(4,NULL)) t(id,items),"
        + " UNNEST(t.items) WITH ORDINALITY u(item,pos) ORDER BY t.id, u.pos",
        [[1, Ten, 1L], [1, Twenty, SecondPosition], [Second, Thirty, 1L], [Second, null, SecondPosition]]);

    /// <summary>Explicitly lateral unnest skips empty and null lists while preserving null elements.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task ExplicitLateralOrdinality() => GroupingAssertions.CheckAsync(
        "SELECT t.id, u.item, u.pos FROM (VALUES (1,[10,20]),(2,[30,NULL]),(3,[]),(4,NULL)) t(id,items),"
        + " LATERAL UNNEST(t.items) WITH ORDINALITY u(item,pos) ORDER BY t.id, u.pos",
        [[1, Ten, 1L], [1, Twenty, SecondPosition], [Second, Thirty, 1L], [Second, null, SecondPosition]]);
}
