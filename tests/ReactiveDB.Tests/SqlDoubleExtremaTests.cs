// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>SQL DOUBLE extrema preserve the row engine's equality domain and representations.</summary>
public sealed class SqlDoubleExtremaTests
{
    /// <summary>Global and grouped extrema lower for empty, null, filtered and multi-batch inputs.</summary>
    /// <param name="rows">Input size.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(5000)]
    public async Task SqlEquivalence(int rows)
    {
        var db = await SqlVectorizedFixture.CreateAsync(rows);
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT COUNT(d) AS c, MIN(d) AS lo, MAX(d) AS hi FROM t", SqlVectorizedFixture.Aggregate);
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT SUM(d) AS s, AVG(d) AS a, MIN(d) AS lo, MAX(d) AS hi FROM t", SqlVectorizedFixture.Aggregate);
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT MIN(d) AS lo, MAX(d) AS hi FROM t WHERE k = 2", SqlVectorizedFixture.FilteredAggregate);
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT MIN(d) AS lo, MAX(d) AS hi FROM t WHERE k > 100", SqlVectorizedFixture.FilteredAggregate);
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT k, MIN(d) AS lo FROM t GROUP BY k", SqlVectorizedFixture.Grouped);
    }

    /// <summary>Nonfinite values do not invoke decimal summation, and nulls are skipped.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task NonfiniteSql()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (d DOUBLE)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES (NULL), (CAST('NaN' AS DOUBLE)), (CAST('Infinity' AS DOUBLE)), (CAST('-Infinity' AS DOUBLE)), (1e300), (-1e300), (1)",
            CancellationToken.None);
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT COUNT(d) AS c, MIN(d) AS lo, MAX(d) AS hi FROM t", SqlVectorizedFixture.Aggregate);
    }

    /// <summary>Kernel results equal independent SQL comparison bit for bit, including decimal ties and NaN payloads.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task KernelPreservesFirstTies()
    {
        const double High = 2.0;
        const int NullRows = 3;
        var adjacent = Math.BitIncrement(1.0);
        double[][] cases =
        [
            [], [-0.0, 0.0], [0.0, -0.0],
            [adjacent, 1.0, Math.BitIncrement(adjacent)],
            [double.Epsilon, -double.Epsilon, 0.0],
            [double.NaN, BitConverter.UInt64BitsToDouble(0x7ff8000000000001)],
            [double.NaN, double.PositiveInfinity, double.NegativeInfinity, -1e300, 1e300, 1.0],
            [1.0, High, -1.0, double.NaN, High, -1.0],
            [(double)decimal.MaxValue, (double)decimal.MinValue, 0.0],
        ];
        foreach (var values in cases)
        {
            SqlDoubleExtrema state = default;
            double? minimum = null;
            double? maximum = null;
            foreach (var value in values)
            {
                if (minimum is null || SqlComparison.Compare(value, minimum) < 0)
                {
                    minimum = value;
                }

                if (maximum is null || SqlComparison.Compare(value, maximum) > 0)
                {
                    maximum = value;
                }

                // Separate batches also exercise ties against earlier batches.
                state.Add(new(VectorColumns.Constant(value, false, 1), null), CancellationToken.None);
            }

            await Assert.That(state.Count).IsEqualTo(values.LongLength);
            await Assert.That(Bits(state.Minimum)).IsEqualTo(Bits(minimum));
            await Assert.That(Bits(state.Maximum)).IsEqualTo(Bits(maximum));
        }

        SqlDoubleExtrema nulls = default;
        nulls.Add(new(VectorColumns.Constant(0.0, true, NullRows), null), CancellationToken.None);
        await Assert.That(nulls.Count).IsEqualTo(0L);
        await Assert.That(nulls.Minimum).IsNull();
        await Assert.That(nulls.Maximum).IsNull();
    }

    /// <summary>Extracts a representation without conflating zero signs or NaN payloads.</summary>
    /// <param name="value">Extreme.</param>
    /// <returns>Bits or null.</returns>
    private static ulong? Bits(double? value) => value is { } number ? BitConverter.DoubleToUInt64Bits(number) : null;
}
