// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks labels and bindings in computed batch projections.</summary>
public sealed class SqlComputedAliasTests
{
    /// <summary>Two full batches and a partial tail.</summary>
    private const int RecordCount = 4099;

    /// <summary>Computed and direct aliases retain their names and values across execution paths.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ComputedAndDirectAliases()
    {
        var db = await SqlVectorizedFixture.CreateAsync(RecordCount);
        const string sql = "SELECT a AS id, d + 1 AS shifted, s AS label FROM t WHERE a IS NOT NULL LIMIT 1";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, "scan, filter, computed projection");
        await Assert.That(result.StartsWith("id=Int32:-13;shifted=Double:", StringComparison.Ordinal)).IsTrue();
        await Assert.That(result.Contains(";label=String:x;", StringComparison.Ordinal)).IsTrue();
    }

    /// <summary>Qualified operands bind to the same input columns as their unqualified counterparts.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task QualifiedOperands()
    {
        var db = await SqlVectorizedFixture.CreateAsync(RecordCount);
        const string sql = "SELECT t.a AS id, t.d + t.a AS total, t.s AS label FROM t WHERE a IS NOT NULL LIMIT 19";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, "scan, filter, computed projection");
        await Assert.That(result.StartsWith("id=Int32:-13;total=Double:", StringComparison.Ordinal)).IsTrue();
        await Assert.That(result.Contains(";label=String:x;", StringComparison.Ordinal)).IsTrue();
    }

    /// <summary>Repeated source columns and expressions keep separate output labels in wide results.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WideMixedProjection()
    {
        var db = await SqlVectorizedFixture.CreateAsync(RecordCount);
        const string sql = "SELECT a AS first_id, d + 1 AS plus_one, s AS label, a AS second_id, d - 1 AS minus_one, d + 1 AS repeated, g AS group_id FROM t";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, "scan, computed projection");
        await Assert.That(result.StartsWith("first_id=:;plus_one=:;label=String:x;second_id=:;minus_one=:;repeated=:;group_id=Int64:0;", StringComparison.Ordinal)).IsTrue();
    }
}
