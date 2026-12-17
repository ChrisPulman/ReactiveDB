// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks numeric precision policies and mapped CLR operands.</summary>
public sealed class PrecisionTests
{
    /// <summary>Checks decimal policies, optional precision, and null propagation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task DecimalPolicies()
    {
        const decimal three = 3M;
        const decimal two = 2M;
        const decimal down = 120M;
        const decimal middle = 130M;
        const decimal up = 140M;
        const decimal rounded = 1.235M;
        const decimal truncated = 1.23M;
        const int unchanged = 123;
        await GroupingAssertions.CheckAsync(
            "SELECT ROUND(2.5), ROUND(-2.5), TRUNC(-2.9), ROUND(125.0,-1), ROUND_EVEN(125.0,-1), ROUND_BANKERS(135.0,-1), TRUNC(-129.9,-1), ROUND(1.2345,3), TRUNC(1.239,2)",
            [[three, -three, -two, middle, down, up, -down, rounded, truncated]]);
        await GroupingAssertions.CheckAsync(
            "SELECT ROUND(NULL), TRUNC(NULL,2), ROUND(2,NULL), ROUND_EVEN(NULL,2), ROUND_BANKERS(2,NULL), ROUND(123,-2147483648), ROUND(123,2147483647)",
            [[null, null, null, null, null, 0, unchanged]]);
    }

    /// <summary>Checks all supported integer widths and precision operand widths.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task MappedIntegers()
    {
        const decimal down = 120M;
        const decimal scaled = 1.24M;
        object[] values = [(sbyte)125, (byte)125, (short)125, (ushort)125, 125, 125U, 125L, 125UL, (Int128)125];
        foreach (var value in values)
        {
            var columns = new Dictionary<string, Func<object, object?>> { ["v"] = static row => row };
            var row = await new[] { value }.ToAsyncEnumerable().QuerySql("SELECT ROUND_EVEN(v,-1) AS r, TRUNC(v,-1) AS t FROM inputs", columns).SingleAsync();
            await Assert.That(row["r"] is Int128 wide ? (decimal)wide : Convert.ToDecimal(row["r"], System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo(down);
            var expected = value switch
            {
                byte or ushort or uint => typeof(long),
                ulong => typeof(Int128),
                _ => value.GetType(),
            };
            await Assert.That(row["r"]!.GetType()).IsEqualTo(expected);
            await Assert.That(row["t"]!.GetType()).IsEqualTo(value.GetType());
            await Assert.That(row["t"] is Int128 result ? (decimal)result : Convert.ToDecimal(row["t"], System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo(down);
        }

        object[] precisions = [(sbyte)2, (byte)2, (short)2, (ushort)2, 2, 2L];
        foreach (var precision in precisions)
        {
            var columns = new Dictionary<string, Func<object, object?>> { ["p"] = static row => row };
            var row = await new[] { precision }.ToAsyncEnumerable().QuerySql("SELECT ROUND(1.235,p) AS r FROM inputs", columns).SingleAsync();
            await Assert.That(row["r"]).IsEqualTo(scaled);
        }
    }

    /// <summary>Checks binary midpoint correction in both directions and truncation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task FloatingPolicies()
    {
        const double below = 2.675;
        const double above = 2.685;
        const double exact = 2.625;
        const double down = 2.67;
        const double up = 2.69;
        const double away = 2.63;
        const double scale = 100;
        const float midpoint = 2.5F;
        const float lower = 2F;
        var columns = new Dictionary<string, Func<double, object?>> { ["v"] = static row => row };
        foreach (var (value, expected) in new[] { (below, down), (-below, -down), (exact, away), (above, up) })
        {
            var row = await new[] { value }.ToAsyncEnumerable().QuerySql("SELECT ROUND(v,2) AS r, TRUNC(v,2) AS t FROM inputs", columns).SingleAsync();
            await Assert.That(row["r"]).IsEqualTo(expected);
            await Assert.That(row["t"]).IsEqualTo(Math.Truncate(value * scale) / scale);
        }

        var floats = new Dictionary<string, Func<float, object?>> { ["v"] = static row => row };
        float[] singles = [midpoint];
        var result = await singles.ToAsyncEnumerable().QuerySql("SELECT ROUND_EVEN(v,0) AS r FROM inputs", floats).SingleAsync();
        await Assert.That(result["r"]).IsEqualTo(lower);
    }

    /// <summary>Exercises extreme scales and exact tie handling.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ExtremeScales()
    {
        const double rounded = 130D;
        const double original = 125D;
        const int even = 140;
        const int below = 120;
        await GroupingAssertions.CheckAsync(
            "SELECT ROUND(125e0,-1), ROUND(125e0,-400), TRUNC(125e0,-400), ROUND(125e0,400), ROUND(125e0,23), ROUND(1.5,-50)",
            [[rounded, 0D, original, original, original, 0M]]);
        await GroupingAssertions.CheckAsync(
            "SELECT ROUND_EVEN(135,-1), ROUND(124,-1), ROUND(125,-1), ROUND_EVEN(136,-1)",
            [[even, below, (int)rounded, even]]);
        var columns = new Dictionary<string, Func<double, object?>> { ["v"] = static row => row };
        double[] inputs = [double.PositiveInfinity];
        var result = await inputs.ToAsyncEnumerable().QuerySql("SELECT round(v,-400) AS r FROM inputs", columns).SingleAsync();
        await Assert.That(result["r"]).IsEqualTo(double.PositiveInfinity);
    }

    /// <summary>Rejects invalid arity, noninteger precision, and result overflow.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task InvalidOperands()
    {
        string[] invalid =
        [
            "SELECT ROUND(true)", "SELECT ROUND()", "SELECT ROUND(1,2,3)", "SELECT TRUNC()",
            "SELECT ROUND_EVEN(1)", "SELECT ROUND_BANKERS(1)", "SELECT ROUND(1,1.5)", "SELECT TRUNC(1,'2')",
        ];
        foreach (var sql in invalid)
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
        }

        var columns = new Dictionary<string, Func<sbyte, object?>> { ["v"] = static row => row };
        await Assert.That(async () => await new[] { sbyte.MaxValue }.ToAsyncEnumerable().QuerySql("SELECT ROUND(v,-1) FROM inputs", columns).SingleAsync()).Throws<OverflowException>();
    }
}
