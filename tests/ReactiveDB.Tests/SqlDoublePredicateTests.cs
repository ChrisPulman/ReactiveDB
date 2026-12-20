// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>SQL DOUBLE comparison lowering and decimal, null and nonfinite parity.</summary>
public sealed class SqlDoublePredicateTests
{
    /// <summary>Typed constants and adjacent values match the shared SQL comparison exactly.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KernelMatchesSqlComparison()
    {
        double[] values =
        [
            double.NaN, double.NegativeInfinity, double.PositiveInfinity, -0.0, 0.0, double.Epsilon, -double.Epsilon,
            1e-28, -1e-28, 1, Math.BitIncrement(1), Math.BitDecrement(1), 1e300, -1e300,
            (double)decimal.MaxValue, (double)decimal.MinValue, (double)long.MaxValue,
        ];
        object[] constants =
        [
            1, 1L, 1M, 1D, decimal.MaxValue, decimal.MinValue, long.MaxValue, long.MinValue,
            double.NaN, double.PositiveInfinity, double.NegativeInfinity, 0M, 1e-28M, 1e300,
        ];
        var batch = new VectorBatch<double>(VectorColumns.Flat<double>(values, null), null);
        var selected = new int[values.Length];
        foreach (var constant in constants)
        {
            var filter = new SqlDoublePredicateFilter(constant);
            foreach (var comparison in Enum.GetValues<VectorComparison>())
            {
                var expected = new List<int>();
                for (var index = 0; index < values.Length; index++)
                {
                    if (VectorKernels.Matches(SqlComparison.Compare(values[index], constant), comparison))
                    {
                        expected.Add(index);
                    }
                }

                foreach (var mode in new[] { VectorExecution.Vector, VectorExecution.Scalar })
                {
                    var count = filter.Filter(batch, comparison, mode, selected, CancellationToken.None);
                    await Assert.That(selected.AsSpan(0, count).SequenceEqual(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(expected))).IsTrue();
                }
            }
        }

        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        await Assert.That(() => new SqlDoublePredicateFilter(0).Filter(batch, VectorComparison.Equal, VectorExecution.Vector, selected, source.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Clustered boundaries preserve interior NaNs and decimal ties.</summary>
    /// <param name="last">Value at the end of the batch.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1D)]
    [Arguments(0D)]
    public async Task ClusteredEndpoints(double last)
    {
        double[] values = [1D, double.NaN, Math.BitIncrement(1D), last];
        var batch = new VectorBatch<double>(VectorColumns.Flat<double>(values, null), null);
        var filter = new SqlDoublePredicateFilter(1D);
        var output = new int[values.Length];
        var count = filter.Filter(batch, VectorComparison.Greater, VectorExecution.Vector, output, CancellationToken.None);

        // The runtime's decimal conversion determines whether the adjacent value is a tie.
        const int adjacentIndex = 2;
        var includesAdjacent = (decimal)values[adjacentIndex] > decimal.One;
        await Assert.That(count).IsEqualTo(includesAdjacent ? adjacentIndex : 1);
        await Assert.That(output[0]).IsEqualTo(1);
        if (includesAdjacent)
        {
            await Assert.That(output[1]).IsEqualTo(adjacentIndex);
        }
    }

    /// <summary>All comparison operators match both reference engines across batches.</summary>
    /// <param name="comparison">Comparison symbol.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("=")]
    [Arguments("<>")]
    [Arguments("!=")]
    [Arguments("<")]
    [Arguments("<=")]
    [Arguments(">")]
    [Arguments(">=")]
    public async Task Comparisons(string comparison)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (d DOUBLE, k INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t SELECT CASE WHEN i % 11 = 0 THEN NULL ELSE i / 8.0 - 130 END, i % 3 FROM range(4201) r(i)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES (CAST('NaN' AS DOUBLE), 0), (CAST('Infinity' AS DOUBLE), 0), (CAST('-Infinity' AS DOUBLE), 0), "
            + "(-0.0, 1), (1e-300, 1), (1.0000000000000002, 1), (1.000000000000002, 1), (1e300, 2), "
            + "(7.922816251426434e28, 2), (-7.922816251426434e28, 2), (1e-28, 2)", CancellationToken.None);
        string[] literals =
        [
            "1", "+1", "1.0", "1e0", "1E0", "-1.25e+1", "0.5", "9007199254740993", "1e300", "1e-300",
            "79228162514264337593543950335", "-79228162514264337593543950335", "CAST('NaN' AS DOUBLE)",
            "CAST('Infinity' AS DOUBLE)", "CAST('-Infinity' AS DOUBLE)",
        ];
        foreach (var literal in literals)
        {
            _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT COUNT(*) AS c FROM t WHERE d {comparison} {literal}", SqlVectorizedFixture.FilteredAggregate);
            _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT COUNT(*) AS c FROM t WHERE {literal} {comparison} d", SqlVectorizedFixture.FilteredAggregate);
        }

        _ = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            $"SELECT k, COUNT(*) AS c FROM t WHERE (d {comparison} 1 OR k = 2) AND d BETWEEN -1.5 AND 2e2 GROUP BY k",
            SqlVectorizedFixture.FilteredGrouped);
    }

    /// <summary>Unsupported literals and expressions keep the row path.</summary>
    /// <param name="predicate">WHERE clause.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("d > x")]
    [Arguments("d > '1'")]
    [Arguments("d > '")]
    [Arguments("d > 1.2.3")]
    [Arguments("d > 1e")]
    [Arguments("d > CAST('x' AS DOUBLE)")]
    [Arguments("d > CAST('1' AS INTEGER)")]
    [Arguments("d > CAST('1' DOUBLE)")]
    [Arguments("d > CAST('1' AS DOUBLE")]
    [Arguments("d > CAST '1' AS DOUBLE)")]
    [Arguments("d > CAST(1 AS DOUBLE)")]
    [Arguments("d > CAST()")]
    [Arguments("d > CAST('' AS DOUBLE)")]
    [Arguments("d > +1.25e")]
    [Arguments("d > 12345678901234567890123456789012345678.1")]
    [Arguments("d > 12345678901234567890123456789012345678")]
    public async Task Unsupported(string predicate) =>
        await Assert.That(SqlVectorizedPredicate.Parse(predicate, static name => name == "d" ? 0 : -1, out _, static _ => true)).IsNull();

    /// <summary>Empty and null-only batches do not match numeric comparisons.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyAndNulls()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (d DOUBLE)", CancellationToken.None);
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT COUNT(*) AS c FROM t WHERE d <> 0", SqlVectorizedFixture.FilteredAggregate);
        _ = await db.ExecuteSqlAsync("INSERT INTO t SELECT NULL FROM range(300) r(i)", CancellationToken.None);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT COUNT(*) AS c FROM t WHERE d <> 0 OR d = CAST('NaN' AS DOUBLE)", SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(result).IsEqualTo("c=Int64:0;\n");
    }
}
