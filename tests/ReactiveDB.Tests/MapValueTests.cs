// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB.Tests;

/// <summary>Exercises ordered SQL maps and scalar versus list lookup semantics.</summary>
public sealed class MapValueTests
{
    /// <summary>Entry count.</summary>
    private const int Two = 2;

    /// <summary>Checks positional metadata, lookup and null-valued entries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Entries()
    {
        const string sql = "SELECT cardinality(m), map_keys(m)[2], map_values(m)[1], m['x'], m['missing'], "
            + "map_extract_value(m,'x'), map_contains(m,'y'), map_contains(m,'missing'), "
            + "map_extract(m,'x')[1], length(element_at(m,'missing')), length(map_extract(m,'y')), "
            + "length(map_extract(m,NULL)), map_contains(m,NULL), map_extract_value(m,NULL) "
            + "FROM (SELECT map(['x','y'],[1,NULL]) AS m) q";
        await GroupingAssertions.CheckAsync(sql, [[(long)Two, "y", 1, 1, null, 1, true, false, 1, 0L, 1L, 0L, null, null]]);
    }

    /// <summary>Checks empty maps, null propagation and compatible numeric keys.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyAndNull()
    {
        const string sql = "SELECT cardinality(map()), cardinality(map([],[])), map(NULL,[1]), map([1],NULL), "
            + "map_keys(NULL), map_extract(NULL,1), map_extract_value(NULL,1), map_contains(NULL,1), "
            + "map([1],[2])[1::BIGINT], map([[1,2]],['ok'])[[1,2]]";
        await GroupingAssertions.CheckAsync(sql, [[0L, 0L, null, null, null, null, null, null, Two, "ok"]]);
    }

    /// <summary>Checks map equality, hash and lexicographic SQL comparisons.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Comparison()
    {
        var token = CancellationToken.None;
        var snapshot = new Database().Current;
        const string sql = "SELECT map([1],[2]) AS a, map([1::BIGINT],[2]) AS b, map([1],[1]) AS c, map([2],[2]) AS d";
        var row = await snapshot.QuerySql(sql, token).SingleAsync(token);
        var first = row["a"]!;
        await Assert.That(first.Equals(row["b"])).IsTrue();
        await Assert.That(first.GetHashCode()).IsEqualTo(row["b"]!.GetHashCode());
        await Assert.That(first.Equals(row["c"])).IsFalse();
        await Assert.That(first.Equals(row["d"])).IsFalse();
        await Assert.That(first.Equals(null)).IsFalse();
        var matches = await snapshot.QuerySql($"SELECT a FROM ({sql}) t WHERE a = b AND c < a AND a < d", token).CountAsync(token);
        await Assert.That(matches).IsEqualTo(1);
    }

    /// <summary>Checks the public read-only view and both enumeration paths.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Ordered()
    {
        var row = await new Database().Current.QuerySql("SELECT map(['b','a'],[1,2]) AS entries", CancellationToken.None).SingleAsync();
        var entries = (IReadOnlyList<KeyValuePair<object, object?>>)row["entries"]!;
        await Assert.That(entries.Count).IsEqualTo(Two);
        await Assert.That(entries[0].Key).IsEqualTo("b");
        await Assert.That(entries[1].Value).IsEqualTo(Two);
        var index = 0;
        foreach (var entry in (IEnumerable)entries)
        {
            await Assert.That(entry).IsEqualTo(entries[index]);
            index++;
        }

        await Assert.That(index).IsEqualTo(Two);
    }

    /// <summary>Verifies that mapped arrays are detached, including nested bytes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Snapshot()
    {
        var key = new[] { 1 };
        byte[] bytes = [1];
        var fields = new Dictionary<string, Func<int, object?>> { ["k"] = _ => key, ["v"] = _ => bytes };
        var result = await Enumerable.Range(0, 1).ToAsyncEnumerable().QuerySql("SELECT map([k],[v]) AS pairs FROM data", fields, CancellationToken.None).SingleAsync();
        var entries = (IReadOnlyList<KeyValuePair<object, object?>>)result["pairs"]!;
        key[0] = Two;
        bytes[0] = Two;
        await Assert.That(((IList)entries[0].Key)[0]).IsEqualTo(1);
        await Assert.That(((Blob)entries[0].Value!).Bytes[0]).IsEqualTo((byte)1);
    }

    /// <summary>Rejects mismatched dimensions, null and duplicate keys, invalid arity and wrong types.</summary>
    /// <param name="expression">Invalid expression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("map([1],[])")]
    [Arguments("map([NULL],[1])")]
    [Arguments("map([1,1::BIGINT],[1,2])")]
    [Arguments("map([1])")]
    [Arguments("map_keys(1,2)")]
    [Arguments("map_values(1)")]
    [Arguments("map_extract(1,1)")]
    public async Task Invalid(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).SingleAsync()).Throws<FormatException>();
}
