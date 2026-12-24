// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks numeric promotion in vectorized computed projections.</summary>
public sealed class SqlComputedPromotionTests
{
    /// <summary>Fixture divisor.</summary>
    private const double Divisor = 2D;

    /// <summary>Fixture small value.</summary>
    private const double SmallValue = -6.5D;

    /// <summary>Two full batches and a partial tail, including both BIGINT extremes.</summary>
    private const int RecordCount = 4099;

    /// <summary>Mixed widths, operand orders and literal types preserve row arithmetic and nulls.</summary>
    /// <param name="count">Number of generated input rows.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(RecordCount)]
    public async Task MixedNumericExpressionsMatchRowEngine(int count)
    {
        var db = await SqlVectorizedFixture.CreateAsync(count);
        string[] queries =
        [
            "SELECT a + d AS v, d + a AS reverse FROM t",
            "SELECT b - d AS v, d - b AS reverse FROM t",
            "SELECT a * d AS v, d * b AS other FROM t",
            "SELECT d + 2147483648 AS v, 2147483648 - d AS reverse FROM t",
            "SELECT a + 1e0 AS v, 1e0 * b AS other FROM t",
            "SELECT d + 1.25 AS v, 1.25 - d AS reverse FROM t",
            "SELECT a + 0.125 AS v, (b - 1.25) * 0.5 AS product, 2.50 % a AS remainder FROM t",
            "SELECT a // 1.25 AS v, 1.25 // a AS reverse, (b + 0.25) / d AS ratio FROM t",
            "SELECT (a / 2) + d AS v, (b / 2) * 1e0 AS other FROM t",
        ];
        foreach (var sql in queries)
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, "scan, computed projection");
            await Assert.That(result).IsNotEqualTo(string.Empty);
            await Assert.That(result.StartsWith('!')).IsFalse();
        }
    }

    /// <summary>Null lanes never promote stale pooled values, including across a validity word boundary.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DecimalPromotionSkipsUninitializedLanes()
    {
        const int width = VectorColumns.BitsPerWord;
        const decimal reading = -1.25M;
        const int secondWordLanes = 2;
        var input = new decimal[width + secondWordLanes];
        Array.Fill(input, reading);
        var output = new double[input.Length];
        Array.Fill(output, double.NaN);
        SqlComputedKernel.WidenDecimals(input, [1UL << (width - 1), 1UL], output);
        await Assert.That(output[0]).IsEqualTo(0D);
        await Assert.That(output[width - 1]).IsEqualTo((double)reading);
        await Assert.That(output[width]).IsEqualTo((double)reading);
        await Assert.That(output[width + 1]).IsEqualTo(0D);
    }

    /// <summary>Integral division promotes to double, including values outside exact double integer precision.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task IntegralDivisionPromotesExtremeValues()
    {
        var db = await SqlVectorizedFixture.CreateAsync(RecordCount);
        const string sql = "SELECT a / 2 AS small, b / 2 AS large FROM t WHERE b = 9223372036854775807";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, "scan, filter, computed projection");
        await Assert.That(result.StartsWith('!')).IsFalse();
        var rows = await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsGreaterThan(0);
        await Assert.That(rows[0]["small"]).IsEqualTo(SmallValue);
        await Assert.That(rows[0]["large"]).IsEqualTo((double)long.MaxValue / Divisor);
    }
}
