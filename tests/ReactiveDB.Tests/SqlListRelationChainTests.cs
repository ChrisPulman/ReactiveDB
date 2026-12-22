// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks dependent list relation chains and their independent ordinality.</summary>
public sealed class SqlListRelationChainTests
{
    /// <summary>Expands nested lists through qualified references and restarts inner ordinality.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NestedListChain()
    {
        const int two = 2;
        const int three = 3;
        await GroupingAssertions.CheckAsync(
            "SELECT t.id,a.p,b.value,b.p FROM (VALUES (1,[[1,2],[],[3]]),(2,[[2],[1,3]])) t(id,items) "
            + "CROSS JOIN LATERAL UNNEST(t.items) WITH ORDINALITY a(items,p) "
            + "CROSS JOIN LATERAL UNNEST(a.items) WITH ORDINALITY b(value,p) ORDER BY t.id,a.p,b.p",
            [[1, 1L, 1, 1L], [1, 1L, two, (long)two], [1, (long)three, three, 1L], [two, 1L, two, 1L], [two, (long)two, 1, 1L], [two, (long)two, three, (long)two]]);
    }

    /// <summary>Uses preceding list values and qualified outer columns in a dependent range.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListAndRangeChain()
    {
        const int two = 2;
        await GroupingAssertions.CheckAsync(
            "SELECT t.id,u.value,u.p,r.i,r.p FROM (VALUES (1,[0,2]),(2,[1])) t(id,items) "
            + "CROSS JOIN LATERAL UNNEST(t.items) WITH ORDINALITY u(value,p) "
            + "CROSS JOIN LATERAL range(t.id,u.value+t.id) WITH ORDINALITY r(i,p) ORDER BY t.id,u.p,r.p",
            [[1, two, (long)two, 1L, 1L], [1, two, (long)two, (long)two, (long)two], [two, 1, 1L, (long)two, 1L]]);
    }
}
