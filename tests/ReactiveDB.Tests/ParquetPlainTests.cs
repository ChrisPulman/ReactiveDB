// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks PLAIN wire fixtures and hostile page bounds.</summary>
public sealed class ParquetPlainTests
{
    /// <summary>Physical type name.</summary>
    private const string BooleanType = "BOOLEAN";

    /// <summary>Physical type name.</summary>
    private const string IntegerType = "INT32";

    /// <summary>Physical type name.</summary>
    private const string LongType = "INT64";

    /// <summary>Physical type name.</summary>
    private const string BytesType = "BYTE_ARRAY";

    /// <summary>Physical type name.</summary>
    private const string FixedType = "FIXED_LEN_BYTE_ARRAY";

    /// <summary>Fixture value.</summary>
    private const int FullByte = 255;

    /// <summary>Fixture value.</summary>
    private const int HighLength = 127;

    /// <summary>Fixture value.</summary>
    private const int Payload = 99;

    /// <summary>Fixture value.</summary>
    private const int LargeLength = 8;

    /// <summary>Fixture value.</summary>
    private const int Pair = 2;

    /// <summary>Checks every physical type against explicit bytes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Fixtures()
    {
        await Check(BooleanType, [true, false, true, false, false, false, false, true, true], "8501");
        await Check(BooleanType, [false, true, false, true, false, true, false, true], "AA");
        await Check(IntegerType, [1, -1, int.MinValue], "01000000FFFFFFFF00000080");
        await Check(LongType, [1L, -1L, long.MinValue], "0100000000000000FFFFFFFFFFFFFFFF0000000000000080");
        await Check("FLOAT", [1F, -0F, float.PositiveInfinity], "0000803F000000800000807F");
        await Check("DOUBLE", [1D, -0D, double.NegativeInfinity], "000000000000F03F0000000000000080000000000000F0FF");
        await Check(BytesType, [Array.Empty<byte>(), new byte[] { 0, FullByte }], "000000000200000000FF");
        await Check(FixedType, [new byte[] { 1, Pair }, new byte[] { FullByte, 0 }], "0102FF00", Pair);
        foreach (var type in new[] { BooleanType, IntegerType, LongType, "FLOAT", "DOUBLE", BytesType, FixedType })
        {
            await Check(type, [], string.Empty, Pair);
        }

        await Assert.That((bool)ParquetPlain.Decode(BooleanType, [FullByte], 1)[0]).IsTrue();
    }

    /// <summary>Rejects invalid arguments, truncated payloads and trailing bytes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Invalid()
    {
        await Assert.That(static () => ParquetPlain.Encode(IntegerType, null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => ParquetPlain.Encode(null!, [])).Throws<ArgumentNullException>();
        await Assert.That(static () => ParquetPlain.Encode("UNKNOWN", [])).Throws<ArgumentException>();
        await Assert.That(static () => ParquetPlain.Encode(FixedType, [])).Throws<ArgumentException>();
        await Assert.That(static () => ParquetPlain.Encode(BooleanType, [null!])).Throws<ArgumentNullException>();
        await Assert.That(static () => ParquetPlain.Encode(IntegerType, [null!])).Throws<ArgumentNullException>();
        await Assert.That(static () => ParquetPlain.Encode(IntegerType, [1L])).Throws<InvalidCastException>();
        await Assert.That(static () => ParquetPlain.Encode(FixedType, [new byte[] { 1 }], Pair)).Throws<ArgumentException>();
        await Assert.That(static () => ParquetPlain.Decode(IntegerType, null!, 0)).Throws<ArgumentNullException>();
        await Assert.That(static () => ParquetPlain.Decode(IntegerType, [], -1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => ParquetPlain.Decode(LongType, [], int.MaxValue)).Throws<FormatException>();
        await Assert.That(static () => ParquetPlain.Decode(BooleanType, [], 1)).Throws<FormatException>();
        await Assert.That(static () => ParquetPlain.Decode(BooleanType, [0, 0], 1)).Throws<FormatException>();
        await Assert.That(static () => ParquetPlain.Decode(IntegerType, [0], 0)).Throws<FormatException>();
        await Assert.That(static () => ParquetPlain.Decode(BytesType, [FullByte, FullByte, FullByte, FullByte], 1)).Throws<FormatException>();
        await Assert.That(static () => ParquetPlain.Decode(BytesType, [FullByte, FullByte, FullByte, HighLength], 1)).Throws<FormatException>();
        await Assert.That(static () => ParquetPlain.Decode(BytesType, [1, 0, 0, 0, Payload, 0, 0, 0], Pair)).Throws<FormatException>();
        await Assert.That(static () => ParquetPlain.Decode(BytesType, [LargeLength, 0, 0, 0, Payload, Payload, Payload, Payload], Pair)).Throws<FormatException>();
        await Assert.That(static () => ParquetPlain.Decode(FixedType, [], 1, -1)).Throws<ArgumentException>();
    }

    /// <summary>Checks bytes and re-encoding to preserve floating bit patterns.</summary>
    /// <param name="type">Physical type.</param>
    /// <param name="values">CLR values.</param>
    /// <param name="hex">Wire fixture.</param>
    /// <param name="width">Fixed width.</param>
    /// <returns>Test completion.</returns>
    private static async Task Check(string type, object[] values, string hex, int width = 0)
    {
        var bytes = ParquetPlain.Encode(type, values, width);
        await Assert.That(Convert.ToHexString(bytes)).IsEqualTo(hex);
        var decoded = ParquetPlain.Decode(type, Convert.FromHexString(hex), values.Length, width);
        await Assert.That(decoded.Length).IsEqualTo(values.Length);
        await Assert.That(Convert.ToHexString(ParquetPlain.Encode(type, decoded, width))).IsEqualTo(hex);
    }
}
