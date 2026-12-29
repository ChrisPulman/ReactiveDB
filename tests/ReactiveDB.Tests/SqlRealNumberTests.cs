// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Compares the exact numbers of floating values with an unbounded reference.</summary>
public sealed class SqlRealNumberTests
{
    /// <summary>Independent values per case.</summary>
    private const int Groups = 400;

    /// <summary>Largest magnitude of a CLR decimal as a binary exponent.</summary>
    private const int DecimalExponent = 96;

    /// <summary>Digits and scale agree with the shortest text of each value.</summary>
    /// <param name="minimum">Lowest binary exponent.</param>
    /// <param name="maximum">Highest binary exponent.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(-1080, -1000)]
    [Arguments(-1000, -120)]
    [Arguments(-140, -60)]
    [Arguments(-60, 0)]
    [Arguments(0, 54)]
    [Arguments(54, 1023)]
    public async Task PartsAreTheShortestDigits(int minimum, int maximum)
    {
        foreach (var value in RealNumberReference.Adjacent(minimum, Groups, minimum, maximum))
        {
            var (coefficient, scale) = SqlRealNumber.Parts(value);
            await Assert.That(RealNumberReference.Compare((coefficient, -scale), RealNumberReference.Exact(value))).IsEqualTo(0).Because(RealNumberReference.Text(value));
        }
    }

    /// <summary>Values with few binary digits and powers of two have the shortest digits too.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PowersOfTwoAreExact()
    {
        const int lowest = -1074;
        const double few = 3;
        const double ten = 1023;
        const double many = 33_554_431;
        for (var exponent = lowest; exponent < 0; exponent++)
        {
            foreach (var factor in new[] { 1, few, ten, many })
            {
                var value = Math.ScaleB(factor, exponent);
                var (coefficient, scale) = SqlRealNumber.Parts(-value);
                await Assert.That(RealNumberReference.Compare((coefficient, -scale), RealNumberReference.Exact(-value))).IsEqualTo(0).Because(RealNumberReference.Text(value));
            }
        }
    }

    /// <summary>Powers of two whose runtime text is wrong in .NET 10.0.13 keep their own digits, and their neighbors keep others.</summary>
    /// <param name="exponent">Binary exponent.</param>
    /// <param name="digits">Shortest digits, calculated with unbounded integers.</param>
    /// <param name="scale">Fractional scale.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(-25, 29_802_322_387_695_312L, 24)]
    [Arguments(-958, 41_045_368_012_983_762L, 305)]
    [Arguments(-1022, 22_250_738_585_072_014L, 324)]
    [Arguments(-1074, 5L, 324)]
    public async Task PowersOfTwoDifferFromTheirNeighbors(int exponent, long digits, int scale)
    {
        var value = Math.ScaleB(1, exponent);
        await Assert.That(SqlRealNumber.Parts(value)).IsEqualTo((digits, scale));
        await Assert.That(SqlRealNumber.Parts(-value)).IsEqualTo((-digits, scale));
        await Assert.That(SqlRealNumber.Parts(Math.BitDecrement(value))).IsNotEqualTo((digits, scale));
        await Assert.That(SqlRealNumber.Parts(Math.BitIncrement(value))).IsNotEqualTo((digits, scale));
    }

    /// <summary>Conversion from a decimal gives the nearest double, so the digits of a double lead back to it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DecimalsConvertToTheNearestDouble()
    {
        const int smallest = -39;
        const int scale = 28;
        foreach (var value in RealNumberReference.Adjacent(1, Groups, smallest, DecimalExponent))
        {
            var exact = RealNumberReference.Exact(value);
            if (exact.Exponent < -scale)
            {
                continue;
            }

            var number = decimal.Parse(RealNumberReference.Literal(exact), CultureInfo.InvariantCulture);
            await Assert.That(SqlRealNumber.FromDecimal(number)).IsEqualTo(value).Because(RealNumberReference.Text(value));
            await Assert.That(SqlRealNumber.Locate(number)).IsEqualTo((value, 0)).Because(RealNumberReference.Text(value));
        }

        const decimal padded = 0.3000000000000000000000000000M;
        const double expected = 0.3;
        await Assert.That(SqlRealNumber.FromDecimal(padded)).IsEqualTo(expected);
        await Assert.That(SqlRealNumber.FromDecimal(decimal.MinValue)).IsEqualTo(-Math.ScaleB(1, DecimalExponent));
    }

    /// <summary>Equal decimals with different scales share a fingerprint with the double that they equal.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ScalesShareOneFingerprint()
    {
        const decimal value = 32.8908438405478896M;
        const decimal one = 1.0000000000M;
        const decimal padded = 0.3000000000000000000000000000M;
        const double real = 0.3;
        var expected = SqlNumericKeys.Fingerprint(value);
        await Assert.That(SqlNumericKeys.Fingerprint(value * one)).IsEqualTo(expected);
        await Assert.That(SqlNumericKeys.Fingerprint(real)).IsEqualTo(SqlNumericKeys.Fingerprint(padded));
    }

    /// <summary>Values with more fractional digits than a CLR decimal still differ from the nearest decimal.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DigitsBeyondTheDecimalScaleDecideTheOrder()
    {
        const decimal exact = 1e-28M;
        const double value = 1e-28;
        await Assert.That(SqlRealNumber.Compare(value, exact)).IsEqualTo(0);
        await Assert.That(SqlRealNumber.Compare(Math.BitIncrement(value), exact)).IsEqualTo(1);
        await Assert.That(SqlRealNumber.Compare(Math.BitDecrement(value), exact)).IsEqualTo(-1);
    }

    /// <summary>Comparison with integers and decimals next to a value agrees with unbounded arithmetic, and equal numbers hash equally.</summary>
    /// <param name="minimum">Lowest binary exponent.</param>
    /// <param name="maximum">Highest binary exponent.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(-90, -40)]
    [Arguments(-40, 10)]
    [Arguments(10, 60)]
    [Arguments(60, 68)]
    [Arguments(90, 100)]
    [Arguments(100, 135)]
    public async Task OrderAgreesWithUnboundedArithmetic(int minimum, int maximum)
    {
        foreach (var value in RealNumberReference.Adjacent(maximum, Groups, minimum, maximum))
        {
            var exact = RealNumberReference.Exact(value);
            for (var step = -1; step <= 1; step++)
            {
                var number = (Coefficient: exact.Coefficient + step, exact.Exponent);
                foreach (var operand in Operands(number))
                {
                    var expected = RealNumberReference.Compare(exact, number);
                    await Assert.That(Math.Sign(SqlNumericKeys.Compare(value, operand))).IsEqualTo(expected).Because(RealNumberReference.Text(value));
                    await Assert.That(Math.Sign(SqlNumericKeys.Compare(operand, value))).IsEqualTo(-expected).Because(RealNumberReference.Text(value));
                    if (expected == 0)
                    {
                        await Assert.That(SqlNumericKeys.Hash(operand)).IsEqualTo(SqlNumericKeys.Hash(value)).Because(RealNumberReference.Text(value));
                        await Assert.That(SqlNumericKeys.Fingerprint(operand)).IsEqualTo(SqlNumericKeys.Fingerprint(value)).Because(RealNumberReference.Text(value));
                    }

                    var (target, order) = SqlRealNumber.Locate(operand);
                    await Assert.That(Math.Sign(value.CompareTo(target))).IsEqualTo(value.CompareTo(target) == 0 ? 0 : expected).Because(RealNumberReference.Text(value));
                    await Assert.That(order).IsEqualTo(RealNumberReference.Compare(RealNumberReference.Exact(target), number)).Because(RealNumberReference.Text(value));
                }
            }
        }
    }

    /// <summary>Special values order after or before every exact number.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SpecialValuesSurroundExactNumbers()
    {
        const int bits = 1100;
        const int digits = 10;
        const double below = -1e19;
        object[] operands = [(byte)1, 1, 1L, long.MaxValue, ulong.MaxValue, 1.5M, Int128.MaxValue, UInt128.MaxValue, BigInteger.One << bits, new ExactDecimal(Int128.MaxValue / digits, 1)];
        foreach (var operand in operands)
        {
            await Assert.That(SqlRealNumber.Compare(double.NaN, operand)).IsEqualTo(1);
            await Assert.That(SqlRealNumber.Compare(double.PositiveInfinity, operand)).IsEqualTo(1);
            await Assert.That(SqlRealNumber.Compare(double.NegativeInfinity, operand)).IsEqualTo(-1);
        }

        await Assert.That(SqlRealNumber.Compare(below, long.MinValue)).IsEqualTo(-1);
        await Assert.That(SqlRealNumber.Compare((double)long.MinValue, long.MinValue)).IsEqualTo(0);
        await Assert.That(SqlRealNumber.Hash(-0D)).IsEqualTo(SqlRealNumber.Hash(0D));
        await Assert.That(SqlNumericKeys.Fingerprint(double.PositiveInfinity)).IsNotEqualTo(SqlNumericKeys.Fingerprint(double.NegativeInfinity));
        await Assert.That(SqlNumericKeys.Fingerprint(double.NaN)).IsNotEqualTo(SqlNumericKeys.Fingerprint(double.PositiveInfinity));
        await Assert.That(SqlNumericKeys.Fingerprint(double.MaxValue)).IsNotEqualTo(SqlNumericKeys.Fingerprint(double.Epsilon));
        await Assert.That(SqlRealNumber.Locate(double.NaN)).IsEqualTo((double.NaN, 0));
    }

    /// <summary>Conversion to a CLR decimal keeps every digit that fits and rounds the others.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DecimalsRoundOnlyBeyondTheirScale()
    {
        foreach (var value in RealNumberReference.Adjacent(1, Groups, -DecimalExponent, DecimalExponent))
        {
            var text = RealNumberReference.Literal(RealNumberReference.Exact(value));
            await Assert.That(SqlRealNumber.ToDecimal(value)).IsEqualTo(decimal.Parse(text, CultureInfo.InvariantCulture)).Because(RealNumberReference.Text(value));
        }

        await Assert.That(static () => SqlRealNumber.ToDecimal(double.NaN)).Throws<OverflowException>();
        await Assert.That(static () => SqlRealNumber.ToDecimal(double.NegativeInfinity)).Throws<OverflowException>();
    }

    /// <summary>Scaled integers add the same digits as decimal arithmetic until a digit would be lost.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ScaledSumsKeepEveryDigit()
    {
        const int maximum = 63;
        const int runs = 200;
        const int length = 12;
        for (var run = 0; run < runs; run++)
        {
            var units = Int128.Zero;
            var scale = 0;
            var expected = (Coefficient: BigInteger.Zero, Exponent: 0);
            foreach (var value in RealNumberReference.Adjacent(run, length, (run % maximum) - maximum, maximum))
            {
                var before = (units, scale);
                if (SqlRealNumber.TryAdd(value, ref units, ref scale))
                {
                    var exact = RealNumberReference.Exact(value);
                    var common = Math.Min(expected.Exponent, exact.Exponent);
                    expected = (Scale(expected, common) + Scale(exact, common), common);
                    await Assert.That(RealNumberReference.Compare((units, -scale), expected)).IsEqualTo(0);
                    await Assert.That(SqlRealNumber.FromUnits(units, scale)).IsEqualTo(decimal.Parse(RealNumberReference.Literal((units, -scale)), CultureInfo.InvariantCulture));
                }
                else
                {
                    await Assert.That((units, scale)).IsEqualTo(before);
                }
            }
        }
    }

    /// <summary>Values outside the scaled range leave the sum unchanged.</summary>
    /// <param name="value">Value that cannot be added.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(double.NaN)]
    [Arguments(double.PositiveInfinity)]
    [Arguments(1e19)]
    [Arguments(1e-30)]
    [Arguments(0.1)]
    public async Task UnrepresentableSumsAreRejected(double value)
    {
        var initial = (Int128.One << DecimalExponent) - 1;
        var units = initial;
        var scale = 0;
        await Assert.That(SqlRealNumber.TryAdd(value, ref units, ref scale)).IsFalse();
        await Assert.That(units).IsEqualTo(initial);
        await Assert.That(scale).IsEqualTo(0);
    }

    /// <summary>Appends zeros to a coefficient.</summary>
    /// <param name="number">Exact number.</param>
    /// <param name="exponent">Lower power of ten.</param>
    /// <returns>Coefficient at the lower power.</returns>
    private static BigInteger Scale((BigInteger Coefficient, int Exponent) number, int exponent) =>
        number.Coefficient * BigInteger.Pow((BigInteger.One << 3) + (BigInteger.One << 1), number.Exponent - exponent);

    /// <summary>Lists the SQL types that hold a number exactly.</summary>
    /// <param name="number">Coefficient and power of ten.</param>
    /// <returns>Boxed operands.</returns>
    private static List<object> Operands((BigInteger Coefficient, int Exponent) number)
    {
        var result = new List<object>();
        if (number.Exponent >= 0)
        {
            result.Add(number.Coefficient);
            Add(result, number.Coefficient >= long.MinValue && number.Coefficient <= long.MaxValue, () => (long)number.Coefficient);
            Add(result, number.Coefficient.Sign >= 0 && number.Coefficient <= ulong.MaxValue, () => (ulong)number.Coefficient);
            Add(result, number.Coefficient >= Int128.MinValue && number.Coefficient <= Int128.MaxValue, () => (Int128)number.Coefficient);
            Add(result, number.Coefficient.Sign >= 0 && number.Coefficient <= UInt128.MaxValue, () => (UInt128)number.Coefficient);
        }

        const int precision = 38;
        Add(result, number.Exponent <= 0 && number.Exponent >= -precision && BigInteger.Abs(number.Coefficient) < BigInteger.Pow(BigInteger.One << 1, DecimalExponent), () =>
            SqlExactDecimal.Box((Int128)number.Coefficient, -number.Exponent)!);
        return result;
    }

    /// <summary>Adds an operand when its type can hold the number.</summary>
    /// <param name="result">Operands.</param>
    /// <param name="fits">Whether the conversion is exact.</param>
    /// <param name="convert">Conversion.</param>
    private static void Add(List<object> result, bool fits, Func<object> convert)
    {
        if (fits)
        {
            result.Add(convert());
        }
    }
}
