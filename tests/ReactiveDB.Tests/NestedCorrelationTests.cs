// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Exercises qualified references across nested correlated subqueries.</summary>
public sealed class NestedCorrelationTests
{
    /// <summary>Top-level series.</summary>
    private const string Outer = "SELECT i FROM range(4) a(i) ";

    /// <summary>Third input value.</summary>
    private const int Two = 2;

    /// <summary>Fourth input value.</summary>
    private const int Three = 3;

    /// <summary>Number of outer rows.</summary>
    private const int Four = 4;

    /// <summary>Resolves a grandparent reference in a nested scalar projection.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task NestedScalarUsesGrandparent()
    {
        const string sql = "SELECT (SELECT (SELECT c.k FROM range(4) c(k) WHERE c.k = a.i) FROM range(4) b(j) WHERE b.j = a.i) AS result FROM range(4) a(i) ORDER BY i";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(Four);
        for (var index = 0; index < rows.Count; index++)
        {
            await Assert.That(rows[index]["result"]).IsEqualTo((long)index);
        }
    }

    /// <summary>Resolves a grandparent reference inside nested EXISTS.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task NestedExistsUsesGrandparent() =>
        AssertValuesAsync(
            $"{Outer}WHERE EXISTS (SELECT 1 FROM range(1) b(j) WHERE EXISTS (SELECT 1 FROM range(2) c(k) WHERE c.k = a.i)) ORDER BY i",
            [0, 1]);

    /// <summary>Resolves a grandparent reference inside nested IN.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task NestedInUsesGrandparent() =>
        AssertValuesAsync(
            $"{Outer}WHERE EXISTS (SELECT 1 FROM range(1) b(j) WHERE a.i IN (SELECT c.k FROM range(2) c(k) WHERE c.k = a.i)) ORDER BY i",
            [0, 1]);

    /// <summary>Combines parent and grandparent references in the same predicate.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task NestedExistsUsesParentAndGrandparent() =>
        AssertValuesAsync(
            $"{Outer}WHERE EXISTS (SELECT 1 FROM range(4) b(j) WHERE b.j = 1 AND EXISTS (SELECT 1 FROM range(4) c(k) WHERE c.k = a.i AND c.k = b.j)) ORDER BY i",
            [1]);

    /// <summary>Uses the nearest binding when an intermediate alias shadows an outer alias.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task IntermediateAliasShadowsGrandparent() =>
        AssertValuesAsync(
            $"{Outer}WHERE EXISTS (SELECT 1 FROM range(2) a(i) WHERE a.i = 1 AND EXISTS (SELECT 1 FROM range(2) c(k) WHERE c.k = a.i)) ORDER BY i",
            [0, 1, Two, Three]);

    /// <summary>Resolves a reference through multiple intermediate scopes.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task NestedExistsTraversesMultipleScopes() =>
        AssertValuesAsync(
            $"{Outer}WHERE EXISTS (SELECT 1 FROM range(1) b(j) WHERE EXISTS (SELECT 1 FROM range(1) c(k) WHERE EXISTS (SELECT 1 FROM range(2) d(n) WHERE d.n = a.i))) ORDER BY i",
            [0, 1]);

    /// <summary>Rejects a hidden outer column even if the local source has no matching column.</summary>
    /// <param name="input">Inner sources shadowing the enclosing alias.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("range(1) a(x)")]
    [Arguments("range(1) b(y) CROSS JOIN range(1) a(x)")]
    [Arguments("range(1) b(y) CROSS JOIN range(1) a(x) CROSS JOIN range(1) c(z)")]
    public async Task MissingShadowedColumn(string input)
    {
        var sql = $"SELECT (SELECT (SELECT a.i) FROM {input}) AS n FROM range(2) a(i)";
        await Assert.That(() => new Database().Current.QuerySql(sql, CancellationToken.None)).Throws<ArgumentException>();
    }

    /// <summary>Reads both sides of a joined parent along with an outer value.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task JoinedParent() =>
        AssertValuesAsync(
            "SELECT i FROM range(3) a(i) WHERE EXISTS (SELECT 1 FROM range(2) b(j) CROSS JOIN range(1) d(n) "
            + "WHERE EXISTS (SELECT 1 FROM range(2) c(k) WHERE c.k = a.i AND c.k = b.j + d.n)) ORDER BY i",
            [0, 1]);

    /// <summary>Checks that independently replayed scans bind their own outer rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IndependentReaders()
    {
        const string sql = "SELECT (SELECT (SELECT a.i)) AS n FROM range(3) a(i)";
        var query = new Database().Current.QuerySql(sql, CancellationToken.None);
        await using var first = query.GetAsyncEnumerator();
        await using var second = query.GetAsyncEnumerator();
        await Assert.That(await first.MoveNextAsync()).IsTrue();
        await Assert.That(await first.MoveNextAsync()).IsTrue();
        await Assert.That(await second.MoveNextAsync()).IsTrue();
        await Assert.That(first.Current["n"]).IsEqualTo(1L);
        await Assert.That(second.Current["n"]).IsEqualTo(0L);
        await Assert.That(await first.MoveNextAsync()).IsTrue();
        await Assert.That(first.Current["n"]).IsEqualTo((long)Two);
    }

    /// <summary>Reuses a non-series lookup without sharing the projected result between outer rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RepeatedOuterKey()
    {
        const string sql = "SELECT (SELECT (SELECT a.v + b.n) FROM (VALUES (1, 2)) b(k, n) WHERE b.k = a.k) AS total "
            + "FROM (VALUES (1, 10), (1, 20), (2, 30)) a(k, v) ORDER BY v";
        var rows = await ReadRowsAsync(sql);
        int?[] expected = [12, 22, null];
        await Assert.That(rows.Count).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(rows[index]["total"]).IsEqualTo(expected[index]);
        }
    }

    /// <summary>Checks the ordered values of a query.</summary>
    /// <param name="sql">The query to execute.</param>
    /// <param name="expected">The expected values.</param>
    /// <returns>The test task.</returns>
    private static async Task AssertValuesAsync(string sql, int[] expected)
    {
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Count; index++)
        {
            await Assert.That(rows[index]["i"]).IsEqualTo((long)expected[index]);
        }
    }

    /// <summary>Collects rows from a database snapshot.</summary>
    /// <param name="sql">The query to execute.</param>
    /// <returns>The result rows.</returns>
    private static async Task<List<IReadOnlyDictionary<string, object?>>> ReadRowsAsync(string sql)
    {
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        await foreach (var row in new Database().Current.QuerySql(sql, CancellationToken.None))
        {
            rows.Add(row);
        }

        return rows;
    }
}
