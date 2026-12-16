// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks checked 128-bit SQL arithmetic.</summary>
public sealed class WideMathTests
{
    /// <summary>Checks operations, casts and mixed equality.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Arithmetic()
    {
        const int two = 2;
        const int three = 3;
        const short bits = 128;
        const double half = 0.5;
        const double floating = 1.5;
        const decimal fraction = 1.5M;
        const string wide = "CAST('100000000000000000000000000000000000000' AS HUGEINT)";
        var row = await new Database().Current.QuerySql(
            $"SELECT {wide}+1 AS a, {wide}-1 AS b, {wide}*1 AS c, {wide}//2 AS d, {wide}%3 AS r, -{wide} AS n, abs(-{wide}) AS p",
            CancellationToken.None).SingleAsync();
        var value = Int128.Parse("100000000000000000000000000000000000000");
        await Assert.That(row["a"]).IsEqualTo(value + 1);
        await Assert.That(row["b"]).IsEqualTo(value - 1);
        await Assert.That(row["c"]).IsEqualTo(value);
        await Assert.That(row["d"]).IsEqualTo(value / two);
        await Assert.That(row["r"]).IsEqualTo(value % three);
        await Assert.That(row["n"]).IsEqualTo(-value);
        await Assert.That(row["p"]).IsEqualTo(value);
        await GroupingAssertions.CheckAsync(
            "SELECT 1::HUGEINT = 1::HUGEINT, 1 = 1::HUGEINT, 1::HUGEINT < 1.5, 2::HUGEINT > 1.5, 1::HUGEINT/2, bit_count((-1)::HUGEINT)",
            [[true, true, true, true, half, bits]]);
        await GroupingAssertions.CheckAsync("SELECT 1::HUGEINT + 0.5, 0.5 + 1::HUGEINT, 1::HUGEINT < 1.5e0, 1.5e0 > 1::HUGEINT", [[fraction, fraction, true, true]]);
        await GroupingAssertions.CheckAsync("SELECT 1::HUGEINT + 0.5e0, 0.5e0 + 1::HUGEINT", [[floating, floating]]);
        await GroupingAssertions.CheckAsync(
            "SELECT (1::HUGEINT)::DOUBLE, (1::HUGEINT)::DECIMAL, (1::HUGEINT)::BOOLEAN, (0::HUGEINT)::BOOLEAN, "
            + "TRY_CAST(CAST('100000000000000000000000000000000000000' AS HUGEINT) AS DECIMAL)",
            [[1D, 1M, true, false, null]]);
        await GroupingAssertions.CheckAsync(
            "SELECT TRY_CAST(CAST('-100000000000000000000000000000000000000' AS HUGEINT) AS DECIMAL)",
            [[null]]);
        await GroupingAssertions.CheckAsync("SELECT 1::HUGEINT=1", [[true]]);
        await GroupingAssertions.CheckAsync("SELECT list_unique([1::HUGEINT,1]), list_unique([CAST('100000000000000000000000000000000000000' AS HUGEINT)])", [[1, 1]]);
    }

    /// <summary>Wide values can participate in interpolated reductions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WideInterpolation()
    {
        const double middle = 2D;
        const double high = 3D;
        await GroupingAssertions.CheckAsync(
            "SELECT median(i::HUGEINT), quantile_cont(i::HUGEINT, 1::HUGEINT) FROM (VALUES (1),(3)) t(i)",
            [[middle, high]]);
        await GroupingAssertions.CheckAsync("SELECT median(CASE WHEN i = 1 THEN i ELSE i::HUGEINT END) FROM (VALUES (1),(3)) t(i)", [[middle]]);
    }

    /// <summary>Rejects overflowing wide operations.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Overflow()
    {
        var text = Int128.MaxValue.ToString();
        foreach (var operation in new[] { "+1", "*2" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql($"SELECT CAST('{text}' AS HUGEINT){operation}", CancellationToken.None).SingleAsync()).Throws<OverflowException>();
        }
    }
}
