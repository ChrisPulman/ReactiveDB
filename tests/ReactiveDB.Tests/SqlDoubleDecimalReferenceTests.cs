// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks SQL floating casts against an independent unbounded decimal reference.</summary>
public sealed class SqlDoubleDecimalReferenceTests
{
    /// <summary>Magnitude of the smallest binary exponent.</summary>
    private const int SmallestPower = 1074;

    /// <summary>Largest binary exponent.</summary>
    private const int LargestPower = 1023;

    /// <summary>Binary exponent bias including fraction bits.</summary>
    private const int BinaryBias = 1075;

    /// <summary>Bits available in a CLR decimal coefficient.</summary>
    private const int DecimalBits = 96;

    /// <summary>Stored binary fraction width.</summary>
    private const int FractionBits = 52;

    /// <summary>Supported decimal scale count.</summary>
    private const int ScaleCount = 39;

    /// <summary>Largest SQL decimal precision.</summary>
    private const int MaximumPrecision = 38;

    /// <summary>Largest CLR decimal scale.</summary>
    private const int ClrScale = 28;

    /// <summary>Decimal radix.</summary>
    private const int Radix = 10;

    /// <summary>Every finite binary power and both adjacent values preserve their text identity.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EveryPowerAndNeighborRoundTripsThroughSqlText()
    {
        var text = SqlCast.Resolve("VARCHAR");
        var real = SqlCast.Resolve("DOUBLE");
        for (var exponent = -SmallestPower; exponent <= LargestPower; exponent++)
        {
            foreach (var value in Neighbors(Math.ScaleB(1, exponent)))
            {
                var written = text(value);
                await Assert.That(written).IsNotNull();
                var restored = real(written!);
                await Assert.That(BitConverter.DoubleToUInt64Bits((double)restored!)).IsEqualTo(BitConverter.DoubleToUInt64Bits(value)).Because(Description(value));
                var expected = RealNumberReference.Exact(value);
                if (!double.IsInteger(value))
                {
                    await Assert.That(RealNumberReference.Compare(ParseText((string)written!), expected)).IsEqualTo(0).Because(Description(value));
                }

                var reference = RealNumberReference.Literal(expected);
                await Assert.That(real(reference)).IsEqualTo((object)value).Because(Description(value));
            }
        }
    }

    /// <summary>Every binary power and neighbor follows the documented decimal and binary rounding domains.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EveryPowerAndNeighborCastsAtEveryDecimalScale()
    {
        var converters = new Func<object, object?>[ScaleCount];
        for (var i = 0; i < converters.Length; i++)
        {
            converters[i] = SqlCast.FixedPoint(MaximumPrecision, i);
        }

        for (var exponent = -SmallestPower; exponent <= LargestPower; exponent++)
        {
            foreach (var value in Neighbors(Math.ScaleB(1, exponent)))
            {
                var number = RealNumberReference.Exact(value);
                for (var scale = 0; scale < converters.Length; scale++)
                {
                    await CheckCast(value, number, scale, converters[scale]);
                }
            }
        }
    }

    /// <summary>Halfway decimal values and adjacent doubles round away from zero at every supported scale.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task HalfwayValuesAndNeighborsUseOneDecimalRounding()
    {
        for (var scale = 0; scale <= MaximumPrecision; scale++)
        {
            var convert = SqlCast.FixedPoint(MaximumPrecision, scale);

            // Multiplication by 10^scale leaves the odd numerator 5^scale over two.
            foreach (var value in Neighbors(Math.ScaleB(1, -scale - 1)))
            {
                await CheckCast(value, RealNumberReference.Exact(value), scale, convert);
            }

            const int half = 5;
            const int oneAndHalf = 15;
            const int twoAndHalf = 25;
            const int carry = 95;
            const int afterCarry = 105;
            const int exactBinaryHalf = 125;
            const int longerCarry = 995;
            foreach (var coefficient in new[] { half, oneAndHalf, twoAndHalf, carry, afterCarry, exactBinaryHalf, longerCarry })
            {
                var literal = RealNumberReference.Literal((coefficient, -scale - 1));
                var center = double.Parse(literal, CultureInfo.InvariantCulture);
                foreach (var value in Neighbors(center))
                {
                    await CheckCast(value, RealNumberReference.Exact(value), scale, convert);
                    if (scale <= ClrScale)
                    {
                        await CheckCast(value, RealNumberReference.Exact(value), scale, SqlCast.FixedPoint(ClrScale, scale), ClrScale);
                    }
                }
            }
        }
    }

    /// <summary>Known formatting regressions retain their independent shortest decimal digits in SQL casts.</summary>
    /// <param name="exponent">Binary exponent.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(-25)]
    [Arguments(-958)]
    public async Task RuntimeFormattingRegressionsHaveIndependentSqlResults(int exponent)
    {
        var value = Math.ScaleB(1, exponent);
        var literal = RealNumberReference.Literal(RealNumberReference.Exact(value));
        var query = $"SELECT CAST(CAST('{literal}' AS DOUBLE) AS DECIMAL({MaximumPrecision}, {MaximumPrecision})) AS value, "
            + $"CAST(CAST(CAST('{literal}' AS DOUBLE) AS VARCHAR) AS DOUBLE) AS restored";
        var row = await new Database().Current.QuerySql(query, CancellationToken.None).SingleAsync();
        await Assert.That(row["restored"]).IsEqualTo((object)value);
        await CheckCast(value, RealNumberReference.Exact(value), MaximumPrecision, _ => row["value"]);
    }

    /// <summary>Largest finite values fail decimal casts and smallest subnormals round to zero.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExtremesRespectTheDecimalDomain()
    {
        const int minimumNormal = -1022;
        var subnormal = Math.BitDecrement(Math.ScaleB(1, minimumNormal));
        var text = SqlCast.Resolve("VARCHAR");
        var real = SqlCast.Resolve("DOUBLE");
        foreach (var value in new[] { double.MaxValue, -double.MaxValue, double.Epsilon, -double.Epsilon, subnormal, -subnormal, 0D, -0D })
        {
            var restored = (double)real(text(value)!)!;
            await Assert.That(BitConverter.DoubleToUInt64Bits(restored)).IsEqualTo(BitConverter.DoubleToUInt64Bits(value));
            for (var scale = 0; scale <= MaximumPrecision; scale++)
            {
                await CheckCast(value, RealNumberReference.Exact(value), scale, SqlCast.FixedPoint(MaximumPrecision, scale));
            }
        }
    }

    /// <summary>Checks conversion against independently rounded unbounded digits.</summary>
    /// <param name="value">Floating source.</param>
    /// <param name="number">Independent shortest decimal number.</param>
    /// <param name="scale">Target decimal scale.</param>
    /// <param name="convert">SQL cast converter.</param>
    /// <param name="precision">Target precision.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckCast(double value, (BigInteger Coefficient, int Exponent) number, int scale, Func<object, object?> convert, int precision = MaximumPrecision)
    {
        // One assertion for each of the 240,000 combinations would take minutes, so only a difference reaches the assertion library.
        var expected = Expected(value, number, scale);
        var actual = convert(value);
        if (Matches(expected, actual, scale, precision))
        {
            return;
        }

        var wanted = $"{expected} with {scale} decimal places";
        await Assert.That($"{actual ?? "NULL"}").IsEqualTo(wanted).Because($"{Description(value)}, DECIMAL({precision},{scale})");
    }

    /// <summary>Compares a converted value with the exact coefficient.</summary>
    /// <param name="expected">Exact coefficient.</param>
    /// <param name="actual">Converted value.</param>
    /// <param name="scale">Target decimal scale.</param>
    /// <param name="precision">Target precision.</param>
    /// <returns>Whether both are the same number, or the number does not fit and the value is null.</returns>
    private static bool Matches(BigInteger expected, object? actual, int scale, int precision)
    {
        if (actual is null || BigInteger.Abs(expected) >= BigInteger.Pow(Radix, precision))
        {
            return actual is null && BigInteger.Abs(expected) >= BigInteger.Pow(Radix, precision);
        }

        var parts = SqlExactDecimal.Parts(actual);
        return RealNumberReference.Compare((parts.Coefficient, -parts.Scale), (expected, -scale)) == 0;
    }

    /// <summary>Applies the documented CLR decimal domain before the wider exact binary domain.</summary>
    /// <param name="value">Floating source.</param>
    /// <param name="number">Independent shortest decimal number.</param>
    /// <param name="scale">Target scale.</param>
    /// <returns>Expected signed coefficient.</returns>
    private static BigInteger Expected(double value, (BigInteger Coefficient, int Exponent) number, int scale)
    {
        var maximum = (BigInteger.One << DecimalBits) - 1;
        if (scale <= ClrScale)
        {
            var rounded = Round(number, scale);
            if (BigInteger.Abs(rounded) <= maximum)
            {
                return rounded;
            }
        }

        var bits = BitConverter.DoubleToUInt64Bits(Math.Abs(value));
        var stored = (int)(bits >> FractionBits);
        var significand = (BigInteger)(bits & ((1UL << FractionBits) - 1));
        if (stored != 0)
        {
            significand += BigInteger.One << FractionBits;
        }

        var exponent = Math.Max(stored, 1) - BinaryBias;
        var numerator = significand * BigInteger.Pow(Radix, scale);
        if (exponent >= 0)
        {
            return Math.Sign(value) * (numerator << exponent);
        }

        var denominator = BigInteger.One << -exponent;
        var result = BigInteger.DivRem(numerator, denominator, out var rest);
        return Math.Sign(value) * ((rest << 1) >= denominator ? result + 1 : result);
    }

    /// <summary>Rounds a signed decimal coefficient once, with ties away from zero.</summary>
    /// <param name="number">Source decimal number.</param>
    /// <param name="scale">Requested fractional digits.</param>
    /// <returns>Signed target coefficient.</returns>
    private static BigInteger Round((BigInteger Coefficient, int Exponent) number, int scale)
    {
        var places = number.Exponent + scale;
        if (places >= 0)
        {
            return number.Coefficient * BigInteger.Pow(Radix, places);
        }

        var divisor = BigInteger.Pow(Radix, -places);
        var quotient = BigInteger.DivRem(BigInteger.Abs(number.Coefficient), divisor, out var remainder);
        return number.Coefficient.Sign * ((remainder << 1) >= divisor ? quotient + 1 : quotient);
    }

    /// <summary>Enumerates a positive value and its neighbors with both signs.</summary>
    /// <param name="value">Positive center.</param>
    /// <returns>Six signed adjacent values.</returns>
    private static IEnumerable<double> Neighbors(double value)
    {
        foreach (var neighbor in new[] { Math.BitDecrement(value), value, Math.BitIncrement(value) })
        {
            yield return neighbor;
            yield return -neighbor;
        }
    }

    /// <summary>Reads decimal text using only unbounded integer arithmetic.</summary>
    /// <param name="text">SQL text representation.</param>
    /// <returns>Signed decimal coefficient and exponent.</returns>
    private static (BigInteger Coefficient, int Exponent) ParseText(string text)
    {
        var pieces = text.Split(['e', 'E']);
        var exponent = pieces.Length == 1 ? 0 : int.Parse(pieces[1], CultureInfo.InvariantCulture);
        var point = pieces[0].IndexOf('.');
        if (point >= 0)
        {
            exponent -= pieces[0].Length - point - 1;
        }

        return (BigInteger.Parse(pieces[0].Replace(".", string.Empty, StringComparison.Ordinal), CultureInfo.InvariantCulture), exponent);
    }

    /// <summary>Identifies a floating value without depending on runtime decimal formatting.</summary>
    /// <param name="value">Floating value.</param>
    /// <returns>Exact hexadecimal binary identity.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Description(double value) => BitConverter.DoubleToUInt64Bits(value).ToString("X16", CultureInfo.InvariantCulture);
}
