// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB.Tests;

/// <summary>Checks structural SQL operations on mapped CLR collections.</summary>
public sealed class MappedListTests
{
    /// <summary>Combines numeric representations and nested list containers.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task DistinctAndOrder()
    {
        const int two = 2;
        object?[] inputs = [new[] { 1, two }, new ArrayList { 1L, (decimal)two }, new[] { 1 }, new[] { two }];
        var columns = new Dictionary<string, Func<object?, object?>> { ["v"] = static row => row };
        var rows = await inputs.ToAsyncEnumerable().QuerySql("SELECT DISTINCT v FROM inputs ORDER BY v", columns).ToArrayAsync();
        const int expected = 3;
        await Assert.That(rows.Length).IsEqualTo(expected);
        await Assert.That(((IList)rows[0]["v"]!).Count).IsEqualTo(1);
        await Assert.That(((IList)rows[1]["v"]!).Count).IsEqualTo(two);
        var equal = await inputs.ToAsyncEnumerable().QuerySql("SELECT v = [1,2] AS matched FROM inputs", columns).ToArrayAsync();
        await Assert.That((bool)equal[0]["matched"]!).IsTrue();
        await Assert.That((bool)equal[1]["matched"]!).IsTrue();
        var mixed = await inputs.ToAsyncEnumerable().QuerySql("SELECT list_unique([v,[1,2]]) AS n FROM inputs", columns).ToArrayAsync();
        await Assert.That(mixed[0]["n"]).IsEqualTo(1);
        await Assert.That(mixed[1]["n"]).IsEqualTo(1);
        await Assert.That(mixed[two]["n"]).IsEqualTo(two);
    }

    /// <summary>Hashes nested arrays and rejects cycles at the depth boundary.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task NestedAndCycles()
    {
        object?[] values = [new object?[] { new[] { 1 }, null }, new ArrayList { new ArrayList { 1M }, null }];
        var columns = new Dictionary<string, Func<object?, object?>> { ["v"] = static row => row };
        var result = await values.ToAsyncEnumerable().QuerySql("SELECT DISTINCT v FROM inputs", columns).ToArrayAsync();
        await Assert.That(result.Length).IsEqualTo(1);
        var cycle = new ArrayList();
        _ = cycle.Add(cycle);
        object?[] cyclic = [cycle];
        await Assert.That(async () => await cyclic.ToAsyncEnumerable().QuerySql("SELECT DISTINCT v FROM inputs", columns).ToArrayAsync()).Throws<InvalidOperationException>();
    }
}
