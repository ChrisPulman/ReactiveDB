// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks extreme decimal precision for IEEE floating-point operands.</summary>
public sealed class IeeePrecisionTests
{
    /// <summary>Finite values, signed zeros, infinities and NaNs in both floating domains.</summary>
    private static readonly object[] Inputs =
    [
        1.25D, -1.25D, 0D, -0D, double.Epsilon, -double.Epsilon, double.MaxValue, -double.MaxValue,
        double.PositiveInfinity, double.NegativeInfinity, double.NaN,
        1.25F, -1.25F, 0F, -0F, float.Epsilon, -float.Epsilon, float.MaxValue, -float.MaxValue,
        float.PositiveInfinity, float.NegativeInfinity, float.NaN,
    ];

    /// <summary>Retains type and IEEE special values while extreme negative scales produce signed zero.</summary>
    /// <param name="function">Rounding policy name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("round")]
    [Arguments("trunc")]
    [Arguments("round_even")]
    [Arguments("round_bankers")]
    [Arguments("roundbankers")]
    public async Task ExtremePrecision_PreservesIeeeValues(string function)
    {
        var columns = new Dictionary<string, Func<object, object?>> { ["v"] = static value => value };
        var sql = $"SELECT {function}(v,-400) AS n, {function}(v,-2147483648) AS extreme_n, "
            + $"{function}(v,400) AS p, {function}(v,2147483647) AS extreme_p FROM inputs";
        foreach (var input in Inputs)
        {
            var row = await new[] { input }.ToAsyncEnumerable().QuerySql(sql, columns).SingleAsync();
            await CheckAsync(input, row["n"], true);
            await CheckAsync(input, row["extreme_n"], true);
            await CheckAsync(input, row["p"], false);
            await CheckAsync(input, row["extreme_p"], false);
        }
    }

    /// <summary>Finite scale factors preserve signed zeros and avoid intermediate overflow.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task FiniteScalingBoundaries()
    {
        const string sql = "SELECT round(-0.1e0) AS nearest, trunc(-0.01e0,1) AS cut, "
            + "round_even(CAST(-1 AS FLOAT),-1) AS tens, round(1.7976931348623157e308,1) AS maximum";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await CheckAsync(-1D, row["nearest"], true);
        await CheckAsync(-1D, row["cut"], true);
        await CheckAsync(-1F, row["tens"], true);
        await CheckAsync(double.MaxValue, row["maximum"], false);
    }

    /// <summary>Checks the result type and exact sign or unchanged IEEE value.</summary>
    /// <param name="input">Original floating value.</param>
    /// <param name="result">SQL result.</param>
    /// <param name="negativePrecision">Whether finite results should be signed zero.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(object input, object? result, bool negativePrecision)
    {
        if (input is double value)
        {
            var actual = await Assert.That(result).IsTypeOf<double>();
            if (double.IsNaN(value))
            {
                await Assert.That(double.IsNaN(actual)).IsTrue();
                return;
            }

            var expected = negativePrecision && double.IsFinite(value) ? Math.CopySign(0D, value) : value;
            await Assert.That(BitConverter.DoubleToInt64Bits(actual)).IsEqualTo(BitConverter.DoubleToInt64Bits(expected));
            return;
        }

        var single = (float)input;
        var actualSingle = await Assert.That(result).IsTypeOf<float>();
        if (float.IsNaN(single))
        {
            await Assert.That(float.IsNaN(actualSingle)).IsTrue();
            return;
        }

        var expectedSingle = negativePrecision && float.IsFinite(single) ? MathF.CopySign(0F, single) : single;
        await Assert.That(BitConverter.SingleToInt32Bits(actualSingle)).IsEqualTo(BitConverter.SingleToInt32Bits(expectedSingle));
    }
}
