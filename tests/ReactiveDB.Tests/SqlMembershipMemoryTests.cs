// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies bounded retention of membership subquery keys.</summary>
public sealed class SqlMembershipMemoryTests
{
    /// <summary>Capacity for one retained numeric key.</summary>
    private const int OneKeyBudget = 160;

    /// <summary>Capacity for the complete test input.</summary>
    private const int MemoryBudget = 4096;

    /// <summary>Input cardinality.</summary>
    private const int InputCount = 8;

    /// <summary>Upper retained endpoint.</summary>
    private const int Two = 2;

    /// <summary>Value beyond both endpoints.</summary>
    private const int Three = 3;

    /// <summary>Each correlated set replaces its predecessor within a one-key budget.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CorrelatedSetsReleasePreviousKeys()
    {
        using var resources = new SqlQueryResources(OneKeyBudget, 0);
        using var account = new SqlStatementLimits.AccountScope(resources);
        var rows = await new Database().Current.QuerySql("SELECT i FROM range(8) a(i) WHERE a.i IN (SELECT b.j FROM range(8) b(j) WHERE b.j = a.i)", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(InputCount);
        await Assert.That(resources.MemoryReservedBytes).IsEqualTo(0L);
    }

    /// <summary>Failed subquery materialization releases keys already retained.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UncorrelatedSetReleasesAfterFailure()
    {
        using var resources = new SqlQueryResources(OneKeyBudget, 0);
        using var account = new SqlStatementLimits.AccountScope(resources);
        await Assert.That(static async () =>
            await new Database().Current.QuerySql("SELECT 1 WHERE 1 IN (SELECT j FROM range(8) b(j))", CancellationToken.None).ToArrayAsync()).Throws<InvalidOperationException>();
        await Assert.That(resources.MemoryReservedBytes).IsEqualTo(0L);
    }

    /// <summary>Stopping the parent stream returns the uncorrelated set's reservation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EarlyDisposalReleasesSet()
    {
        using var resources = new SqlQueryResources(MemoryBudget, 0);
        using var account = new SqlStatementLimits.AccountScope(resources);
        await using (var cursor = new Database().Current.QuerySql("SELECT i FROM range(8) a(i) WHERE i IN (SELECT j FROM range(8) b(j))", CancellationToken.None).GetAsyncEnumerator())
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(resources.MemoryReservedBytes).IsGreaterThan(0L);
        }

        await Assert.That(resources.MemoryReservedBytes).IsEqualTo(0L);
    }

    /// <summary>Duplicate keys and null markers consume no additional reservation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DistinctKeysAreChargedAndReleased()
    {
        using var resources = new SqlQueryResources(MemoryBudget, 0);
        using var account = new SqlStatementLimits.AccountScope(resources);
        using (var set = new SqlMembership(true))
        {
            set.Add(1);
            var retained = resources.MemoryReservedBytes;
            set.Add(1);
            set.Add(null);
            await Assert.That(retained).IsGreaterThan(0L);
            await Assert.That(resources.MemoryReservedBytes).IsEqualTo(retained);
        }

        await Assert.That(resources.MemoryReservedBytes).IsEqualTo(0L);
    }

    /// <summary>A rejected key leaves the existing index and reservation intact.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExhaustedBudgetDoesNotRetainKey()
    {
        using var resources = new SqlQueryResources(0, 0);
        using var account = new SqlStatementLimits.AccountScope(resources);
        using var set = new SqlMembership(true);
        await Assert.That(() => set.Add(1)).Throws<InvalidOperationException>();
        await Assert.That(set.Contains(1)).IsFalse();
        await Assert.That(resources.MemoryReservedBytes).IsEqualTo(0L);
    }

    /// <summary>Streaming extrema do not allocate a membership index.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RangeSummaryDoesNotChargeKeys()
    {
        using var resources = new SqlQueryResources(0, 0);
        using var account = new SqlStatementLimits.AccountScope(resources);
        using var set = new SqlMembership(false);
        set.Add(1);
        set.Add(Two);
        await Assert.That(set.Test(Three, static comparison => comparison > 0, true)).IsTrue();
        await Assert.That(resources.MemoryReservedBytes).IsEqualTo(0L);
    }

    /// <summary>Alternate locale indexes are charged, reused and replaced.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LocaleIndexIsBounded()
    {
        using var resources = new SqlQueryResources(MemoryBudget, 0);
        using var account = new SqlStatementLimits.AccountScope(resources);
        using (var set = new SqlMembership(true))
        {
            set.Add("O");
            var primary = resources.MemoryReservedBytes;
            await Assert.That(set.Contains("ö", SqlCollation.Parse("de.primary"))).IsTrue();
            var combined = resources.MemoryReservedBytes;
            await Assert.That(combined).IsGreaterThan(primary);
            await Assert.That(set.Contains("Ö", SqlCollation.Parse("de.primary"))).IsTrue();
            await Assert.That(resources.MemoryReservedBytes).IsEqualTo(combined);
            await Assert.That(set.Contains("ö", SqlCollation.Parse("sv.primary"))).IsFalse();
            await Assert.That(resources.MemoryReservedBytes).IsEqualTo(combined);
        }

        await Assert.That(resources.MemoryReservedBytes).IsEqualTo(0L);
    }
}
