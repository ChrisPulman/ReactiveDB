// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Tests list table functions with ordinality.</summary>
public sealed class SqlListRelationBasicTests
{
    /// <summary>The number two.</summary>
    private const int Two = 2;

    /// <summary>The number three.</summary>
    private const int Three = 3;

    /// <summary>Accepts LATERAL on the first source and quoted identifiers containing function names.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FirstLateral()
    {
        await GroupingAssertions.CheckAsync("SELECT u.v, u.n FROM LATERAL unnest([1]) WITH ORDINALITY u(v,n)", [[1, 1L]]);
        await Assert.That(SqlUnnestSyntax.Required("\"unnest(\"")).IsFalse();
    }

    /// <summary>Uses the default column names and preserves null elements and their positions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task DefaultColumns() => GroupingAssertions.CheckAsync(
        "SELECT unnest, ordinality FROM unnest([1, NULL, 3]) WITH ORDINALITY ORDER BY ordinality",
        [[1, 1L], [null, (long)Two], [Three, (long)Three]]);

    /// <summary>Retains default column names when only the table is aliased.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task TableAlias() => GroupingAssertions.CheckAsync(
        "SELECT t.unnest, t.ordinality FROM unnest([1, 2]) WITH ORDINALITY AS t ORDER BY t.ordinality",
        [[1, 1L], [Two, (long)Two]]);

    /// <summary>Uses the default ordinal column name when only the value column is aliased.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task PartialColumnAlias() => GroupingAssertions.CheckAsync(
        "SELECT t.value, t.ordinality FROM unnest([1, 2]) WITH ORDINALITY AS t(value) ORDER BY t.ordinality",
        [[1, 1L], [Two, (long)Two]]);

    /// <summary>Uses both supplied column aliases.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task FullColumnAliases() => GroupingAssertions.CheckAsync(
        "SELECT t.value, t.position FROM unnest([1, 2]) WITH ORDINALITY AS t(value, position) ORDER BY t.position",
        [[1, 1L], [Two, (long)Two]]);

    /// <summary>Empty and null lists produce no rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyAndNullLists()
    {
        await GroupingAssertions.CheckAsync("SELECT unnest, ordinality FROM unnest([]) WITH ORDINALITY", []);
        await GroupingAssertions.CheckAsync("SELECT unnest, ordinality FROM unnest(NULL) WITH ORDINALITY", []);
    }
}
