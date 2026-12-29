// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks retained global reduction inputs against the statement account.</summary>
public sealed class SqlRetainedInputTests
{
    /// <summary>Eight scalar inputs fit, but two simultaneous buffers do not.</summary>
    private const string Setup = "CREATE TABLE t (i INTEGER); INSERT INTO t VALUES (1),(2),(3),(4),(5),(6),(7),(8)";

    /// <summary>Values, distinct keys, frequency counters and ranked pairs share the query limit.</summary>
    /// <param name="items">Reductions retaining too much data.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("median(i), list(i)")]
    [Arguments("count(distinct i), count(distinct i+1)")]
    [Arguments("mode(i), histogram(i)")]
    [Arguments("arg_max(i, i, 8), list(i)")]
    [Arguments("string_agg(repeat('a', 600), ',')")]
    public async Task CombinedStorageExceedsLimit(string items)
    {
        var database = new Database();
        await SqlCatalogTestHelpers.SetupAsync(database, Setup);
        _ = await database.ExecuteSqlAsync("SET query_memory_bytes = 1024", default);
        var error = await Assert.That(async () => await database.Current.QuerySql($"SELECT {items} FROM t", default).ToArrayAsync()).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains("query_memory_bytes");
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(database.Current, "SELECT sum(i) FROM t")).IsEqualTo("36");
    }

    /// <summary>Only distinct or accepted observations consume space and a completed scan returns its reservation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReusesReleasedInputStorage()
    {
        const int bytes = 1024;
        var database = new Database();
        await SqlCatalogTestHelpers.SetupAsync(database, Setup);
        _ = await database.ExecuteSqlAsync("SET query_memory_bytes = 1024", default);
        using var account = new SqlQueryResources(bytes, 0);
        using var scope = new SqlStatementLimits.AccountScope(account);
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(database.Current, "SELECT count(distinct i), sum(i) FROM t")).IsEqualTo("8");
        await Assert.That(account.PeakMemoryReservedBytes).IsGreaterThan(0L);
        await Assert.That(account.MemoryReservedBytes).IsEqualTo(0L);
        await Assert.That(await SqlCriterionRows.ReadAsync(database.Current, "SELECT count(distinct i % 2), median(i) FILTER (WHERE i < 4) FROM t")).IsEqualTo("2|2");
        await Assert.That(account.MemoryReservedBytes).IsEqualTo(0L);
    }
}
