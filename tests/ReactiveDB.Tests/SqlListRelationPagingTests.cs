// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies filtering, ordering, paging, and aggregation of list relations with ordinality.</summary>
public sealed class SqlListRelationPagingTests
{
    /// <summary>Preserves source positions when filtered values are sorted.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public Task FilterAndOrderPreserveSourcePositions()
    {
        const int twenty = 20;
        const int thirty = 30;
        const int forty = 40;
        const long third = 3;
        const long fourth = 4;
        const long fifth = 5;

        return GroupingAssertions.CheckAsync(
            "SELECT v,n FROM unnest([30,10,40,20,30]) WITH ORDINALITY t(v,n) WHERE v >= 20 ORDER BY v DESC,n",
            [[forty, third], [thirty, 1L], [thirty, fifth], [twenty, fourth]]);
    }

    /// <summary>Applies limit and offset after filtering and sorting without changing source positions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public Task PagingPreservesSourcePositions()
    {
        const int thirty = 30;
        const long fifth = 5;

        return GroupingAssertions.CheckAsync(
            "SELECT v,n FROM unnest([30,10,40,20,30]) WITH ORDINALITY t(v,n) WHERE v >= 20 ORDER BY v DESC,n LIMIT 2 OFFSET 1",
            [[thirty, 1L], [thirty, fifth]]);
    }

    /// <summary>Aggregates the original positions of filtered elements.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public Task AggregateUsesSourcePositions()
    {
        const long count = 2;
        const long fifth = 5;

        return GroupingAssertions.CheckAsync(
            "SELECT count(*),min(n),max(n) FROM unnest([30,10,40,20,30]) WITH ORDINALITY t(v,n) WHERE v = 30",
            [[count, 1L, fifth]]);
    }
}
