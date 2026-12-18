// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>FLOAT16 logical annotation validation and byte ordering.</summary>
public sealed class ParquetFloat16Tests
{
    /// <summary>Fixture wire constant.</summary>
    private const int Wire6 = 6;

    /// <summary>Fixture wire constant.</summary>
    private const int Wire7 = 7;

    /// <summary>Fixture wire constant.</summary>
    private const int Wire15 = 1;

    /// <summary>Fixture wire constant.</summary>
    private const int Wire16 = 2;

    /// <summary>Checks network ordering, high bits, repeated dictionary values and nulls.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task NetworkOrder()
    {
        for (var bits = 0; bits <= ushort.MaxValue; bits++)
        {
            var raw = new byte[Wire16];
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(raw, (ushort)bits);
            object?[] batch = [raw];
            Parquet.ReadUuidOrConvert(Field(), Wire7, Wire16, batch);
            await Assert.That(BitConverter.HalfToUInt16Bits((Half)batch[0]!)).IsEqualTo((ushort)bits);
        }

        var bytes = Convert.FromHexString("003C");
        object?[] values = [bytes, null];
        await Assert.That(Parquet.ReadFloat16(Field(), Wire7, Wire16, values)).IsTrue();
        await Assert.That(values[0]).IsEqualTo((Half)1);
        await Assert.That(values[1]).IsNull();
        await Assert.That(Parquet.ReadFloat16(new(), Wire7, Wire16, [])).IsFalse();
        await Assert.That(Parquet.ReadFloat16(new() { [10] = new Dictionary<int, object>() }, Wire7, Wire16, [])).IsFalse();
        await Assert.That(Parquet.ReadFloat16(Field(), Wire7, Wire16, [])).IsTrue();
        object?[] routed = [bytes];
        Parquet.ReadUuidOrConvert(Field(), Wire7, Wire16, routed);
        await Assert.That(routed[0]).IsEqualTo(values[0]);
    }

    /// <summary>Rejects malformed combinations and invalid decoded values.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task Invalid()
    {
        await Assert.That(static () => Parquet.ReadFloat16(null!, Wire7, Wire16, [])).Throws<ArgumentNullException>();
        await Assert.That(static () => Parquet.ReadFloat16(Field(), Wire7, Wire16, null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => Parquet.ReadFloat16(Field(), Wire6, Wire16, [])).Throws<FormatException>();
        await Assert.That(static () => Parquet.ReadFloat16(Field(), Wire7, Wire15, [])).Throws<FormatException>();
        var converted = Field();
        converted[Wire6] = 0;
        await Assert.That(() => Parquet.ReadFloat16(converted, Wire7, Wire16, [])).Throws<FormatException>();
        var union = Field();
        ((Dictionary<int, object>)union[10])[1] = new Dictionary<int, object>();
        await Assert.That(() => Parquet.ReadFloat16(union, Wire7, Wire16, [])).Throws<FormatException>();
        var payload = Field();
        ((Dictionary<int, object>)((Dictionary<int, object>)payload[10])[15])[1] = 1;
        await Assert.That(() => Parquet.ReadFloat16(payload, Wire7, Wire16, [])).Throws<FormatException>();
        await Assert.That(static () => Parquet.ReadFloat16(Field(), Wire7, Wire16, [1])).Throws<FormatException>();
        await Assert.That(static () => Parquet.ReadFloat16(Field(), Wire7, Wire16, [new byte[Wire15]])).Throws<FormatException>();
    }

    /// <summary>Creates a FLOAT16 logical annotation.</summary>
    /// <returns>The field metadata.</returns>
    private static Dictionary<int, object> Field() => new() { [10] = new Dictionary<int, object> { [15] = new Dictionary<int, object>() } };
}
