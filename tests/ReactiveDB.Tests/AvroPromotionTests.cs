// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks Avro writer-to-reader primitive promotions.</summary>
public sealed class AvroPromotionTests
{
    /// <summary>Integer writer type.</summary>
    private const string Integer = "\"int\"";

    /// <summary>Long type.</summary>
    private const string Long = "\"long\"";

    /// <summary>Single-precision type.</summary>
    private const string Float = "\"float\"";

    /// <summary>Double-precision type.</summary>
    private const string Double = "\"double\"";

    /// <summary>Text type.</summary>
    private const string String = "\"string\"";

    /// <summary>Binary type.</summary>
    private const string Bytes = "\"bytes\"";

    /// <summary>Integer immediately above exact single-precision range.</summary>
    private const int IntegerRounding = 16_777_217;

    /// <summary>Integer immediately above exact double-precision range.</summary>
    private const long LongRounding = 9_007_199_254_740_993L;

    /// <summary>Integer promotion inputs.</summary>
    private static readonly object[] Integers = [int.MinValue, 0, IntegerRounding, int.MaxValue];

    /// <summary>Long promotion inputs.</summary>
    private static readonly object[] Longs = [long.MinValue, 0L, LongRounding, long.MaxValue];

    /// <summary>Single-precision promotion inputs.</summary>
    private static readonly object[] Floats = [BitConverter.Int32BitsToSingle(int.MinValue), float.Epsilon, float.BitIncrement(1F), float.PositiveInfinity, float.NaN];

    /// <summary>All six numeric promotions preserve the reader CLR type and converted bits.</summary>
    /// <param name="writer">Writer type JSON.</param>
    /// <param name="reader">Reader type JSON.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Integer, Long)]
    [Arguments(Integer, Float)]
    [Arguments(Integer, Double)]
    [Arguments(Long, Float)]
    [Arguments(Long, Double)]
    [Arguments(Float, Double)]
    public async Task NumericPromotion(string writer, string reader)
    {
        var values = writer switch { Integer => Integers, Long => Longs, _ => Floats };
        foreach (var value in values)
        {
            var actual = await AvroResolutionFixture.ValueAsync(writer, reader, value);
            var expected = reader switch
            {
                Long => (object)Convert.ToInt64(value, CultureInfo.InvariantCulture),
                Float => Convert.ToSingle(value, CultureInfo.InvariantCulture),
                _ => Convert.ToDouble(value, CultureInfo.InvariantCulture),
            };
            await Assert.That(actual?.GetType()).IsEqualTo(expected.GetType());
            switch (expected)
            {
                case float single:
                {
                    await Assert.That(BitConverter.SingleToInt32Bits((float)actual!)).IsEqualTo(BitConverter.SingleToInt32Bits(single));
                    break;
                }

                case double number:
                {
                    await Assert.That(BitConverter.DoubleToInt64Bits((double)actual!)).IsEqualTo(BitConverter.DoubleToInt64Bits(number));
                    break;
                }

                default:
                {
                    await Assert.That(actual).IsEqualTo(expected);
                    break;
                }
            }
        }
    }

    /// <summary>String and bytes promotions preserve UTF-8 content in both directions.</summary>
    /// <param name="text">Text including non-ASCII or embedded null characters.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("café 漢字 😀")]
    [Arguments("a\0b")]
    public async Task TextAndBytes(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        var binary = await AvroResolutionFixture.ValueAsync(String, Bytes, text);
        await Assert.That(binary is byte[]).IsTrue();
        await Assert.That(((byte[])binary!).AsSpan().SequenceEqual(bytes)).IsTrue();
        var decoded = await AvroResolutionFixture.ValueAsync(Bytes, String, bytes);
        await Assert.That(decoded is string).IsTrue();
        await Assert.That(decoded).IsEqualTo(text);
    }

    /// <summary>Bytes that are not UTF-8 cannot be promoted to an Avro string.</summary>
    /// <param name="hex">Malformed UTF-8 payload.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("FF")]
    [Arguments("C328")]
    [Arguments("EDA080")]
    public async Task InvalidUtf8(string hex) =>
        await Assert.That(async () => await AvroResolutionFixture.ValueAsync(Bytes, String, Convert.FromHexString(hex)))
            .Throws<InvalidDataException>();
}
