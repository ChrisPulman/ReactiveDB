// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks IEEE magnitude functions retain their floating-point types.</summary>
public sealed class IeeeMagnitudeTests
{
    /// <summary>Finite sample representable at both widths.</summary>
    private const float Sample = 1.25F;

    /// <summary>Magnitude output column.</summary>
    private const string Magnitude = "magnitude";

    /// <summary>Even output column.</summary>
    private const string Rounded = "rounded";

    /// <summary>Nearest even integer away from zero for small nonzero inputs.</summary>
    private const float Pair = 2F;

    /// <summary>Checks FLOAT results, signed zeros, subnormals, infinities and NaN.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FloatValues()
    {
        var negativeZero = BitConverter.Int32BitsToSingle(int.MinValue);
        (float Value, float Abs, float Even)[] cases =
        [
            (0F, 0F, 0F), (negativeZero, 0F, negativeZero),
            (float.Epsilon, float.Epsilon, Pair), (-float.Epsilon, float.Epsilon, -Pair),
            (Sample, Sample, Pair), (-Sample, Sample, -Pair),
            (float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity),
            (float.NegativeInfinity, float.PositiveInfinity, float.NegativeInfinity),
            (float.NaN, float.NaN, float.NaN),
        ];
        var columns = new Dictionary<string, Func<(float Value, float Abs, float Even), object?>> { ["v"] = static item => item.Value };
        var rows = await cases.ToAsyncEnumerable().QuerySql("SELECT abs(v) AS magnitude, even(v) AS rounded FROM inputs", columns).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(cases.Length);
        for (var index = 0; index < cases.Length; index++)
        {
            await CheckFloatAsync(rows[index][Magnitude], cases[index].Abs);
            await CheckFloatAsync(rows[index][Rounded], cases[index].Even);
        }
    }

    /// <summary>Checks DOUBLE results and preserves signs at IEEE boundaries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DoubleValues()
    {
        var negativeZero = BitConverter.Int64BitsToDouble(long.MinValue);
        (double Value, double Abs, double Even)[] cases =
        [
            (0D, 0D, 0D), (negativeZero, 0D, negativeZero),
            (double.Epsilon, double.Epsilon, Pair), (-double.Epsilon, double.Epsilon, -Pair),
            (Sample, Sample, Pair), (-Sample, Sample, -Pair),
            (double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity),
            (double.NegativeInfinity, double.PositiveInfinity, double.NegativeInfinity),
            (double.NaN, double.NaN, double.NaN),
        ];
        var columns = new Dictionary<string, Func<(double Value, double Abs, double Even), object?>> { ["v"] = static item => item.Value };
        var rows = await cases.ToAsyncEnumerable().QuerySql("SELECT abs(v) AS magnitude, even(v) AS rounded FROM inputs", columns).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(cases.Length);
        for (var index = 0; index < cases.Length; index++)
        {
            await CheckDoubleAsync(rows[index][Magnitude], cases[index].Abs);
            await CheckDoubleAsync(rows[index][Rounded], cases[index].Even);
        }
    }

    /// <summary>Checks a FLOAT result, comparing bits except for NaN payloads.</summary>
    /// <param name="result">SQL result.</param>
    /// <param name="expected">Expected value.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckFloatAsync(object? result, float expected)
    {
        await Assert.That(result is float).IsTrue();
        var actual = (float)result!;
        if (float.IsNaN(expected))
        {
            await Assert.That(float.IsNaN(actual)).IsTrue();
            return;
        }

        await Assert.That(BitConverter.SingleToInt32Bits(actual)).IsEqualTo(BitConverter.SingleToInt32Bits(expected));
    }

    /// <summary>Checks a DOUBLE result, comparing bits except for NaN payloads.</summary>
    /// <param name="result">SQL result.</param>
    /// <param name="expected">Expected value.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckDoubleAsync(object? result, double expected)
    {
        await Assert.That(result is double).IsTrue();
        var actual = (double)result!;
        if (double.IsNaN(expected))
        {
            await Assert.That(double.IsNaN(actual)).IsTrue();
            return;
        }

        await Assert.That(BitConverter.DoubleToInt64Bits(actual)).IsEqualTo(BitConverter.DoubleToInt64Bits(expected));
    }
}
