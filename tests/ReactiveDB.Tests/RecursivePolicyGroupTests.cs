// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks collation on recursive columns consumed by grouping and window operators.</summary>
public sealed class RecursivePolicyGroupTests
{
    /// <summary>Groups recursively repeated values using the seed column's comparison policy.</summary>
    /// <param name="policy">Seed text collation.</param>
    /// <param name="expected">Sorted group sizes.</param>
    /// <param name="cancellationToken">Timeout cancellation.</param>
    /// <returns>Test task.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    [Arguments("nocase.noaccent", "24")]
    [Arguments("binary", "222")]
    public async Task GroupByRecursiveColumn(string policy, string expected, CancellationToken cancellationToken)
    {
        var sql = $"{Prefix(policy)}SELECT COUNT(*) AS size FROM t GROUP BY k ORDER BY size";
        var rows = await new Database().Current.QuerySql(sql, cancellationToken).ToArrayAsync(cancellationToken);
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["size"]).IsEqualTo((long)(expected[index] - '0'));
        }
    }

    /// <summary>Counts distinct recursively repeated values according to the seed policy.</summary>
    /// <param name="policy">Seed text collation.</param>
    /// <param name="expected">Number of distinct text values.</param>
    /// <param name="cancellationToken">Timeout cancellation.</param>
    /// <returns>Test task.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    [Arguments("nocase.noaccent", 2L)]
    [Arguments("binary", 3L)]
    public async Task DistinctAggregateRecursiveColumn(string policy, long expected, CancellationToken cancellationToken)
    {
        const long TotalRows = 6;
        var sql = $"{Prefix(policy)}SELECT COUNT(DISTINCT k) AS distinct_count, COUNT(*) AS total FROM t";
        var row = await new Database().Current.QuerySql(sql, cancellationToken).SingleAsync(cancellationToken);
        await Assert.That(row["distinct_count"]).IsEqualTo(expected);
        await Assert.That(row["total"]).IsEqualTo(TotalRows);
    }

    /// <summary>Partitions every recursive row using the seed column's collation.</summary>
    /// <param name="policy">Seed text collation.</param>
    /// <param name="expected">Sorted partition sizes for every row.</param>
    /// <param name="cancellationToken">Timeout cancellation.</param>
    /// <returns>Test task.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    [Arguments("nocase.noaccent", "224444")]
    [Arguments("binary", "222222")]
    public async Task WindowPartitionRecursiveColumn(string policy, string expected, CancellationToken cancellationToken)
    {
        var sql = $"{Prefix(policy)}SELECT COUNT(*) OVER (PARTITION BY k) AS size FROM t ORDER BY size";
        var rows = await new Database().Current.QuerySql(sql, cancellationToken).ToArrayAsync(cancellationToken);
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["size"]).IsEqualTo((long)(expected[index] - '0'));
        }
    }

    /// <summary>Creates two bounded generations of three text values.</summary>
    /// <param name="policy">Seed text collation.</param>
    /// <returns>Recursive query prefix.</returns>
    private static string Prefix(string policy) =>
        $"WITH RECURSIVE t(k, n) AS (SELECT v COLLATE {policy}, 0 FROM (VALUES ('É'), ('e'), ('x')) s(v) UNION ALL SELECT k, n + 1 FROM t WHERE n < 1) ";
}
