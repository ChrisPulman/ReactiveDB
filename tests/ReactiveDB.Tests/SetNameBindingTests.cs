// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Checks name alignment and modifier scope in compound queries.</summary>
public sealed class SetNameBindingTests
{
    /// <summary>Missing columns preserve typed values and receive null padding.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task MissingColumns() => GroupingAssertions.CheckAsync(
        "SELECT CAST(1 AS BIGINT) AS a UNION ALL BY NAME SELECT CAST(1 AS INTEGER) AS b, CAST(1 AS BIGINT) AS a",
        [[1L, null], [1L, 1]]);

    /// <summary>Parentheses restrict operand paging before the outer paging runs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task LocalAndOuterPaging() => GroupingAssertions.CheckAsync(
        "(SELECT v FROM (VALUES (1),(2)) t(v) ORDER BY v DESC LIMIT 1) UNION ALL SELECT 1 AS v ORDER BY v LIMIT 1",
        [[1]]);

    /// <summary>Ambiguous case-insensitive labels fail on either operand.</summary>
    /// <param name="sql">Ambiguous compound query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT 1 AS a, 1 AS A UNION ALL BY NAME SELECT 1 AS b")]
    [Arguments("SELECT 1 AS b UNION BY NAME SELECT 1 AS a, 1 AS A")]
    public async Task DuplicateNames(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();

    /// <summary>The set binder rejects duplicate schemas before enumerating inputs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DuplicateBoundSchema()
    {
        var rows = new Database().Current.QuerySql("SELECT 1 AS a", CancellationToken.None);
        var duplicate = new SqlResult(["a", "A"], rows);
        var single = new SqlResult(["b"], rows);
        await Assert.That(() => SqlSet.Combine(duplicate, single, "UNION BY NAME", CancellationToken.None)).Throws<FormatException>();
        await Assert.That(() => SqlSet.Combine(single, duplicate, "UNION ALL BY NAME", CancellationToken.None)).Throws<FormatException>();
    }
}
