// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Checks lexical resolution of struct fields inside scalar subqueries.</summary>
public sealed class FieldScopeTests
{
    /// <summary>Second input value.</summary>
    private const int Two = 2;

    /// <summary>Expected sum of local and outer fields.</summary>
    private const int Seven = 7;

    /// <summary>Reads an unqualified struct field from the scalar subquery's source.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task LocalStructField() =>
        GroupingAssertions.CheckAsync("SELECT (SELECT s.a FROM (SELECT struct_pack(a := 7) AS s) q) AS value", [[Seven]]);

    /// <summary>Reads an unqualified outer struct field through two nested scopes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task OuterStructAcrossScopes() =>
        GroupingAssertions.CheckAsync(
            "SELECT (SELECT (SELECT s.a FROM range(1) z(n)) FROM range(1) y(n)) AS value "
            + "FROM (SELECT struct_pack(a := 7) AS s) t", [[Seven]]);

    /// <summary>Reads a qualified nested struct path through two enclosing scopes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task QualifiedNestedOuterField() =>
        GroupingAssertions.CheckAsync(
            "SELECT (SELECT (SELECT t.s.child.b FROM range(1) z(n)) FROM range(1) y(n)) AS value "
            + "FROM (SELECT struct_pack(child := struct_pack(b := 7)) AS s) t", [[Seven]]);

    /// <summary>A nearer struct column wins over an identically named outer struct.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task LocalStructShadowsOuter() =>
        GroupingAssertions.CheckAsync(
            "SELECT (SELECT s.a FROM (SELECT struct_pack(a := 2) AS s) q) AS value "
            + "FROM (SELECT struct_pack(a := 7) AS s) t", [[Two]]);

    /// <summary>Combines a local struct and a qualified outer nested struct.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task MixedLocalAndOuterPaths() =>
        GroupingAssertions.CheckAsync(
            "SELECT (SELECT (SELECT s.a + t.s.child.b FROM (SELECT struct_pack(a := 3) AS s) q) "
            + "FROM range(1) y(n)) AS value FROM (SELECT struct_pack(child := struct_pack(b := 4)) AS s) t", [[Seven]]);

    /// <summary>Applies local and outer struct fields together in a scalar predicate.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task PredicateUsesBothScopes() =>
        GroupingAssertions.CheckAsync(
            "SELECT t.n, (SELECT s.a FROM (SELECT struct_pack(a := 2) AS s) q WHERE s.a = t.s.child.b) AS value "
            + "FROM (SELECT n, struct_pack(child := struct_pack(b := n)) AS s FROM (VALUES (1),(2)) v(n)) t ORDER BY n",
            [[1, null], [Two, Two]]);

    /// <summary>A missing field on an intervening struct cannot resolve to a grandparent.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MissingIntermediateField()
    {
        const string sql = "SELECT (SELECT (SELECT s.a) FROM (SELECT struct_pack(b := 2) AS s) q) AS value "
            + "FROM (SELECT struct_pack(a := 7) AS s) t";
        await Assert.That(static async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<ArgumentException>();
    }

    /// <summary>Does not fall back to an outer struct when the local struct lacks a field.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MissingFieldOnShadowingStruct()
    {
        const string sql = "SELECT (SELECT s.a FROM (SELECT struct_pack(b := 2) AS s) q) AS value "
            + "FROM (SELECT struct_pack(a := 7) AS s) t";
        await Assert.That(static async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<ArgumentException>();
    }
}
