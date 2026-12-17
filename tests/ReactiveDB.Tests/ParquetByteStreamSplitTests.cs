// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks byte stream split layout and input validation.</summary>
public sealed class ParquetByteStreamSplitTests
{
    /// <summary>INT32 physical type.</summary>
    private const string Int32Type = "INT32";

    /// <summary>FLOAT physical type.</summary>
    private const string FloatType = "FLOAT";

    /// <summary>Fixed array physical type.</summary>
    private const string FixedType = "FIXED_LEN_BYTE_ARRAY";

    /// <summary>Fixture value.</summary>
    private const int Two = 2;

    /// <summary>Fixture value.</summary>
    private const int Five = 5;

    /// <summary>Fixture value.</summary>
    private const int Six = 6;

    /// <summary>Fixture value.</summary>
    private const float OneAndHalf = 1.5F;

    /// <summary>Fixture value.</summary>
    private const float NegativeTwoAndHalf = -2.5F;

    /// <summary>Fixture value.</summary>
    private const double NegativeOneAndQuarter = -1.25;

    /// <summary>Width of the fixed binary fixture.</summary>
    private const int BinaryWidth = 3;

    /// <summary>Width of a 32-bit value.</summary>
    private const int IntWidth = 4;

    /// <summary>Checks byte stream ordering and physical bit patterns.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Fixtures()
    {
        byte[] expected = [1, 5, 2, 6, 3, 7, 4, 8];
        object[] integers = [0x04030201, 0x08070605];
        await Assert.That(ParquetByteStreamSplit.Encode(Int32Type, integers).SequenceEqual(expected)).IsTrue();
        await Assert.That(ParquetByteStreamSplit.Decode(Int32Type, expected, Two).SequenceEqual(integers)).IsTrue();
        byte[] floatFixture = [0, 0, 0, 0, 0x80, 0x20, 0x3f, 0xc0];
        await Assert.That(ParquetByteStreamSplit.Encode(FloatType, [1.0F, NegativeTwoAndHalf]).SequenceEqual(floatFixture)).IsTrue();
        await Assert.That(ParquetByteStreamSplit.Decode(FloatType, floatFixture, Two).SequenceEqual([1.0F, NegativeTwoAndHalf])).IsTrue();
        object[] binary = [new byte[] { 1, Two, BinaryWidth }, new byte[] { IntWidth, Five, Six }];
        byte[] binaryEncoded = [1, 4, 2, 5, 3, 6];
        await Assert.That(ParquetByteStreamSplit.Encode(FixedType, binary, BinaryWidth).SequenceEqual(binaryEncoded)).IsTrue();
        var decoded = ParquetByteStreamSplit.Decode(FixedType, binaryEncoded, Two, BinaryWidth);
        await Assert.That(((byte[])decoded[0]).SequenceEqual((byte[])binary[0])).IsTrue();
        await Assert.That(((byte[])decoded[1]).SequenceEqual((byte[])binary[1])).IsTrue();
        foreach (var item in new (string Type, object[] Values)[]
        {
            ("INT64", [long.MinValue, long.MaxValue]),
            (FloatType, [OneAndHalf, -0.0F]),
            ("DOUBLE", [double.PositiveInfinity, NegativeOneAndQuarter]),
        })
        {
            var encoded = ParquetByteStreamSplit.Encode(item.Type, item.Values);
            await Assert.That(ParquetByteStreamSplit.Decode(item.Type, encoded, item.Values.Length).SequenceEqual(item.Values)).IsTrue();
        }

        await Assert.That(ParquetByteStreamSplit.Encode(Int32Type, []).Length).IsEqualTo(0);
        await Assert.That(ParquetByteStreamSplit.Decode(Int32Type, [], 0).Length).IsEqualTo(0);
    }

    /// <summary>Rejects malformed payloads and invalid arguments.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidInputs()
    {
        await Assert.That(static () => ParquetByteStreamSplit.Encode(Int32Type, null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => ParquetByteStreamSplit.Decode(Int32Type, null!, 0)).Throws<ArgumentNullException>();
        await Assert.That(static () => ParquetByteStreamSplit.Encode(null!, [])).Throws<ArgumentNullException>();
        await Assert.That(static () => ParquetByteStreamSplit.Encode("BOOLEAN", [])).Throws<ArgumentException>();
        await Assert.That(static () => ParquetByteStreamSplit.Encode(FixedType, [])).Throws<ArgumentException>();
        await Assert.That(static () => ParquetByteStreamSplit.Encode(FixedType, [new byte[1]], IntWidth)).Throws<ArgumentException>();
        await Assert.That(static () => ParquetByteStreamSplit.Encode(Int32Type, [null!])).Throws<ArgumentNullException>();
        await Assert.That(static () => ParquetByteStreamSplit.Decode(Int32Type, [], -1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => ParquetByteStreamSplit.Decode(Int32Type, [1], 1)).Throws<FormatException>();
        await Assert.That(static () => ParquetByteStreamSplit.Decode(Int32Type, [1], 0)).Throws<FormatException>();
        await Assert.That(static () => ParquetByteStreamSplit.Decode("INT64", [], int.MaxValue)).Throws<FormatException>();
    }
}
