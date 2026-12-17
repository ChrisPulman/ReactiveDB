// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies directional rounding and signed-byte classification.</summary>
public sealed class DirectionalTests
{
    /// <summary>Checks aliases, exact decimals, signed results and missing values.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Projections()
    {
        const decimal lower = -3M;
        const decimal upper = -2M;
        const double even = 4D;
        await GroupingAssertions.CheckAsync(
            "SELECT ceil(1), ceiling(-1), floor(1), sign(-1), sign(0), sign(1), even(-3), even(4)",
            [[1D, -1D, 1D, (sbyte)-1, (sbyte)0, (sbyte)1, -even, even]]);
        await GroupingAssertions.CheckAsync(
            "SELECT ceil(d), floor(d) FROM (SELECT CAST(-2.01 AS DECIMAL(8,2)) AS d) AS data",
            [[upper, lower]]);
        await GroupingAssertions.CheckAsync("SELECT ceil(NULL), floor(NULL), sign(NULL), even(NULL)", [[null, null, null, null]]);
    }

    /// <summary>Exercises IEEE values, including subnormals too small to halve.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Mapped()
    {
        const float fraction = 0.5F;
        const double pair = 2D;
        object[] inputs = [fraction, -double.Epsilon, double.PositiveInfinity, double.NegativeInfinity, double.NaN, -0D];
        var columns = new Dictionary<string, Func<object, object?>> { ["v"] = static value => value };
        var rows = await inputs.ToAsyncEnumerable().QuerySql("SELECT ceil(v) AS c, floor(v) AS f, even(v) AS e, sign(v) AS s FROM inputs", columns).ToArrayAsync();
        await Assert.That(rows[0]["c"]).IsEqualTo(1F);
        await Assert.That(rows[0]["f"]).IsEqualTo(0F);
        await Assert.That(rows[1]["e"]).IsEqualTo(-pair);
        await Assert.That(rows[1]["f"]).IsEqualTo(-1D);
        const int positive = 2;
        const int negative = 3;
        const int nan = 4;
        const int zero = 5;
        await Assert.That(rows[positive]["e"]).IsEqualTo(double.PositiveInfinity);
        await Assert.That(rows[positive]["s"]).IsEqualTo((sbyte)1);
        await Assert.That(rows[negative]["s"]).IsEqualTo((sbyte)-1);
        await Assert.That(rows[nan]["s"]).IsEqualTo((sbyte)0);
        await Assert.That(double.IsNaN((double)rows[nan]["e"]!)).IsTrue();
        await Assert.That(double.IsNegative((double)rows[zero]["e"]!)).IsTrue();
    }

    /// <summary>Rejects incorrect arity and nonnumeric input.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Errors()
    {
        foreach (var sql in new[] { "SELECT sign(true)", "SELECT even('2')", "SELECT ceil()", "SELECT floor(1,2)", "SELECT ceiling(DATE '2025-01-01')" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
