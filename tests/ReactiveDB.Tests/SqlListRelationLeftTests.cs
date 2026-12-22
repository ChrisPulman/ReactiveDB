// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies null extension and filtering for dependent list relations.</summary>
public sealed class SqlListRelationLeftTests
{
    /// <summary>Second source row or list position.</summary>
    private const int Two = 2;

    /// <summary>Third source row.</summary>
    private const int Three = 3;

    /// <summary>Fourth source row.</summary>
    private const int Four = 4;

    /// <summary>First non-null list element.</summary>
    private const int Ten = 10;

    /// <summary>Second non-null list element.</summary>
    private const int Twenty = 20;

    /// <summary>Empty and null lists produce a padded row, while a null element retains its position.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EmptyAndNullListsArePadded() =>
        GroupingAssertions.CheckAsync(
            "SELECT t.id,u.v,u.n FROM (VALUES (1,[10,NULL,20]),(2,[]),(3,NULL)) t(id,items) "
            + "LEFT JOIN LATERAL unnest(t.items) WITH ORDINALITY AS u(v,n) ON TRUE ORDER BY t.id,u.n",
            [[1, Ten, 1L], [1, null, (long)Two], [1, Twenty, (long)Three], [Two, null, null], [Three, null, null]]);

    /// <summary>Join filtering keeps original ordinality and pads inputs with no matching elements.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FilteredElementsPreserveLeftRows() =>
        GroupingAssertions.CheckAsync(
            "SELECT t.id,u.v,u.n FROM (VALUES (1,[10,20],10),(2,[10],10),(3,[],10),(4,NULL,10)) t(id,items,cutoff) "
            + "LEFT JOIN LATERAL unnest(t.items) WITH ORDINALITY AS u(v,n) ON u.v > t.cutoff ORDER BY t.id,u.n",
            [[1, Twenty, (long)Two], [Two, null, null], [Three, null, null], [Four, null, null]]);
}
