// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks explicit comparison policies and compound predicates on joined derived columns.</summary>
public sealed class SqlJoinPolicyOverrideTests
{
    /// <summary>Rejects conflicting explicit policies in a join predicate.</summary>
    /// <param name="predicate">Conflicting comparison, optionally within a compound condition.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("l.k COLLATE nocase = r.k COLLATE noaccent")]
    [Arguments("l.k COLLATE nocase = r.k COLLATE noaccent OR l.n = r.n")]
    public async Task ConflictingExplicitPoliciesThrow(string predicate)
    {
        var sql = $"SELECT l.k FROM (SELECT 'a' COLLATE nocase AS k, 1 AS n) l JOIN (SELECT 'a' AS k, 2 AS n) r ON {predicate}";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Applies explicit overrides and inherited policies in join comparisons.</summary>
    /// <param name="predicate">Comparison selecting the explicit policy and execution path.</param>
    /// <param name="expected">Expected matching row count.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("l.k COLLATE binary = r.k", 0)]
    [Arguments("l.k COLLATE nocase.noaccent = r.k", 1)]
    [Arguments("l.k COLLATE binary = r.k OR l.n = r.n", 0)]
    [Arguments("l.k COLLATE nocase.noaccent = r.k OR l.n = r.n", 1)]
    [Arguments("l.k = r.k OR l.n = r.n", 1)]
    [Arguments("l.k <> r.k OR l.n = r.n", 0)]
    [Arguments("l.k = r.k AND l.n < r.n", 1)]
    public async Task JoinComparisonUsesSelectedPolicy(string predicate, int expected)
    {
        var sql = $"SELECT l.k FROM (SELECT 'É' COLLATE nocase.noaccent AS k, 1 AS n) l JOIN (SELECT 'e' AS k, 2 AS n) r ON {predicate}";
        await Assert.That(await new Database().Current.QuerySql(sql, CancellationToken.None).CountAsync()).IsEqualTo(expected);
    }

    /// <summary>A hash miss must not silently accept an incompatible comparison.</summary>
    /// <param name="clause">Join condition over an incompatible right key.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("JOIN (SELECT 42 AS k) r ON l.k = r.k")]
    [Arguments("JOIN (SELECT 42 AS k) r USING (k)")]
    [Arguments("JOIN (SELECT 42 AS k, 1 AS n) r USING (n, k)")]
    [Arguments("ASOF JOIN (SELECT 42 AS k, 1 AS n) r ON l.k = r.k AND l.n >= r.n")]
    public async Task RejectsNonTextKeys(string clause)
    {
        var sql = $"SELECT l.k FROM (SELECT 'abc' COLLATE nocase AS k, 1 AS n) l {clause}";
        var error = await Assert.ThrowsAsync<FormatException>(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync());
        await Assert.That(error!.Message).Contains("COLLATE requires text");
    }
}
