// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Verifies durable encoding of individual variant scalar values.</summary>
public sealed class SqlVariantLeafTests
{
    /// <summary>Timestamp category and valid prefix of a zoned timestamp.</summary>
    private const string TimestampCategory = "TIMESTAMP";

    /// <summary>Category shared by both decimal CLR representations.</summary>
    private const string DecimalCategory = "DECIMAL";

    /// <summary>Preserves each scalar category, CLR type and value through the leaf codec.</summary>
    /// <returns>Asynchronous assertion completion.</returns>
    [Test]
    public async Task RoundTrip_Scalars_PreservesCategoryTypeAndValue()
    {
        const float negativeSingle = -1.25F;
        const decimal scaledDecimal = 123.4500M;
        const byte highestAscii = 127;
        const byte firstHighByte = 128;
        const byte highestByte = 255;
        const int leapYear = 2024;
        const int february = 2;
        const int leapDay = 29;
        const int lateHour = 23;
        const int lateMinute = 59;
        const int lateSecond = 58;
        const int middayHour = 12;
        const int middayMinute = 34;
        const int middaySecond = 56;
        const long fractionalTicks = 1_234_567;
        const double offsetHours = 5.5;
        const long negativeIntervalTicks = -1_234_567_890_123;
        (object Value, string Category)[] cases =
        [
            (true, "BOOLEAN"),
            (false, "BOOLEAN"),
            (sbyte.MinValue, "INT8"),
            (short.MinValue, "INT16"),
            (int.MinValue, "INT32"),
            (long.MinValue, "INT64"),
            (Int128.MinValue, "INT128"),
            (byte.MaxValue, "UINT8"),
            (ushort.MaxValue, "UINT16"),
            (uint.MaxValue, "UINT32"),
            (ulong.MaxValue, "UINT64"),
            (UInt128.MaxValue, "UINT128"),
            (BigInteger.Parse("12345678901234567890123456789012345678901234567890"), "BIGNUM"),
            (negativeSingle, "FLOAT"),
            (double.Epsilon, "DOUBLE"),
            (scaledDecimal, DecimalCategory),
            (ExactDecimal.Parse("-1234567890123456789012345678.900"), DecimalCategory),
            ("text \"quoted\" \n\u2603", "VARCHAR"),
            (new Blob([0, 1, highestAscii, firstHighByte, highestByte]), "BLOB"),
            (BitString.Parse("001011001"), "BIT"),
            (new DateOnly(leapYear, february, leapDay), "DATE"),
            (new TimeOnly(lateHour, lateMinute, lateSecond).Add(TimeSpan.FromTicks(fractionalTicks)), "TIME"),
            (new DateTime(leapYear, february, leapDay, middayHour, middayMinute, middaySecond, DateTimeKind.Utc).AddTicks(fractionalTicks), TimestampCategory),
            (new DateTimeOffset(leapYear, february, leapDay, middayHour, middayMinute, middaySecond, TimeSpan.FromHours(offsetHours)).AddTicks(fractionalTicks), "TIMESTAMPTZ"),
            (TimeSpan.FromTicks(negativeIntervalTicks), "INTERVAL"),
            (Guid.Parse("00112233-4455-6677-8899-aabbccddeeff"), "UUID"),
        ];

        foreach (var (value, category) in cases)
        {
            await Assert.That(SqlVariantTypes.Category(value)).IsEqualTo(category);
            var result = SqlVariantLeaf.Decode(category, SqlVariantLeaf.Encode(value));
            await Assert.That(result.GetType()).IsEqualTo(value.GetType());
            await Assert.That(result).IsEqualTo(value);
            await Assert.That(SqlVariantTypes.Category(result)).IsEqualTo(category);
            await RejectCorruptTagsAsync(category);
        }
    }

    /// <summary>Preserves floating-point bits, decimal scale and temporal metadata.</summary>
    /// <returns>Asynchronous assertion completion.</returns>
    [Test]
    public async Task RoundTrip_Representations_PreservesMetadata()
    {
        const int singleBits = unchecked((int)0x80000000);
        const long doubleBits = long.MinValue;
        const decimal originalDecimal = 123.4500M;
        const double offsetHours = 5.5;
        var single = (float)SqlVariantLeaf.Decode("FLOAT", SqlVariantLeaf.Encode(BitConverter.Int32BitsToSingle(singleBits)));
        var number = (double)SqlVariantLeaf.Decode("DOUBLE", SqlVariantLeaf.Encode(BitConverter.Int64BitsToDouble(doubleBits)));
        var restoredDecimal = (decimal)SqlVariantLeaf.Decode(DecimalCategory, SqlVariantLeaf.Encode(originalDecimal));
        var timestamp = new DateTime(2024, 2, 29, 12, 34, 56, DateTimeKind.Utc);
        var restoredTimestamp = (DateTime)SqlVariantLeaf.Decode(TimestampCategory, SqlVariantLeaf.Encode(timestamp));
        var offset = new DateTimeOffset(2024, 2, 29, 12, 34, 56, TimeSpan.FromHours(offsetHours));
        var restoredOffset = (DateTimeOffset)SqlVariantLeaf.Decode("TIMESTAMPTZ", SqlVariantLeaf.Encode(offset));

        await Assert.That(BitConverter.SingleToInt32Bits(single)).IsEqualTo(singleBits);
        await Assert.That(BitConverter.DoubleToInt64Bits(number)).IsEqualTo(doubleBits);
        await Assert.That(decimal.GetBits(restoredDecimal)).IsEquivalentTo(decimal.GetBits(originalDecimal), TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(restoredTimestamp.Kind).IsEqualTo(timestamp.Kind);
        await Assert.That(restoredOffset.Offset).IsEqualTo(offset.Offset);
    }

    /// <summary>Rejects malformed scalar text and unsupported categories.</summary>
    /// <param name="category">Encoded scalar category.</param>
    /// <param name="text">Malformed payload.</param>
    /// <returns>Asynchronous assertion completion.</returns>
    [Test]
    [Arguments("??????????", "1")]
    [Arguments("UNKNOWN", "1")]
    [Arguments("UNSUPPORTED_CATEGORY", "1")]
    [Arguments("BIGNUM", "bad")]
    [Arguments(DecimalCategory, "d:0:0:0:1")]
    [Arguments("BOOLEAN", "TRUE")]
    [Arguments("INT32", "not-a-number")]
    [Arguments(DecimalCategory, "d:1:2")]
    [Arguments(DecimalCategory, "x:1")]
    [Arguments("BLOB", "!")]
    [Arguments("BIT", "102")]
    [Arguments("DATE", "2024-02-30")]
    [Arguments("UUID", "invalid")]
    public async Task Decode_InvalidPayload_ThrowsFormatException(string category, string text) =>
        await Assert.That(() => SqlVariantLeaf.Decode(category, text)).Throws<FormatException>();

    /// <summary>Rejects numeric payloads outside the declared scalar range.</summary>
    /// <returns>Asynchronous assertion completion.</returns>
    [Test]
    public async Task Decode_Overflow_Throws()
    {
        await Assert.That(static () => SqlVariantLeaf.Decode("INT8", "128")).Throws<OverflowException>();
        await Assert.That(static () => SqlVariantLeaf.Decode("UINT8", "-1")).Throws<OverflowException>();
        await Assert.That(static () => SqlVariantLeaf.Encode(new())).Throws<FormatException>();
    }

    /// <summary>Rejects a changed character at every position of a scalar tag.</summary>
    /// <param name="category">Supported category.</param>
    /// <returns>Test completion.</returns>
    private static async Task RejectCorruptTagsAsync(string category)
    {
        for (var index = 0; index < category.Length; index++)
        {
            var corrupted = category.Remove(index, 1).Insert(index, "?");
            await Assert.That(() => SqlVariantLeaf.Decode(corrupted, "1")).Throws<FormatException>();
            var truncated = category[..index];
            if (truncated is "TIME" or TimestampCategory)
            {
                continue;
            }

            await Assert.That(() => SqlVariantLeaf.Decode(truncated, "1")).Throws<FormatException>();
        }
    }
}
