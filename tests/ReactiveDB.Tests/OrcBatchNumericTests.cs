// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks physical numeric values exposed by ORC batches.</summary>
public sealed class OrcBatchNumericTests
{
    /// <summary>ORC short type.</summary>
    private const int ShortKind = 2;

    /// <summary>ORC integer type.</summary>
    private const int IntegerKind = 3;

    /// <summary>ORC long type.</summary>
    private const int LongKind = 4;

    /// <summary>ORC float type.</summary>
    private const int FloatKind = 5;

    /// <summary>ORC double type.</summary>
    private const int DoubleKind = 6;

    /// <summary>Signed integer extrema retain their CLR widths in the batch column.</summary>
    /// <param name="kind">ORC physical type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(ShortKind)]
    [Arguments(IntegerKind)]
    [Arguments(LongKind)]
    public async Task SignedIntegerExtrema(int kind)
    {
        long[] values = kind switch
        {
            ShortKind => [short.MinValue, 0, short.MaxValue],
            IntegerKind => [int.MinValue, 0, int.MaxValue],
            _ => [long.MinValue, 0, long.MaxValue],
        };
        await using var stream = OrcFixture.Single(kind, values.Length, EncodeSigned(values));
        var actual = await ReadValuesAsync(stream, values.Length);
        for (var index = 0; index < values.Length; index++)
        {
            var expected = kind switch
            {
                ShortKind => (object)(short)values[index],
                IntegerKind => (int)values[index],
                _ => values[index],
            };
            await Assert.That(actual[index]).IsEqualTo(expected);
        }
    }

    /// <summary>Signed bytes retain extrema and null positions from the PRESENT stream.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullableSignedBytes()
    {
        const int byteKind = 1;
        object?[] expected = [(sbyte)1, null, (sbyte)2, null, null, (sbyte)-2, null, (sbyte)-1, sbyte.MinValue, null];
        await using var stream = OrcFixture.Single(byteKind, expected.Length, Convert.FromHexString("FB0102FEFF80"), present: Convert.FromHexString("FEA580"));
        var actual = await ReadValuesAsync(stream, expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(actual[index]).IsEqualTo(expected[index]);
        }
    }

    /// <summary>Floating point columns preserve negative zero, infinities and NaN values.</summary>
    /// <param name="kind">ORC float or double type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(FloatKind)]
    [Arguments(DoubleKind)]
    public async Task FloatingPointBits(int kind)
    {
        const int count = 4;
        var bytes = kind == FloatKind
            ? Convert.FromHexString("000000800000807F000080FF0000C07F")
            : Convert.FromHexString("0000000000000080000000000000F07F000000000000F0FF000000000000F87F");
        await using var stream = OrcFixture.Single(kind, count, bytes);
        var actual = await ReadValuesAsync(stream, count);
        if (kind == FloatKind)
        {
            float[] expected = [-0F, float.PositiveInfinity, float.NegativeInfinity, float.NaN];
            for (var index = 0; index < count; index++)
            {
                var value = (float)actual[index]!;
                if (float.IsNaN(expected[index]))
                {
                    await Assert.That(float.IsNaN(value)).IsTrue();
                    continue;
                }

                await Assert.That(BitConverter.SingleToInt32Bits(value)).IsEqualTo(BitConverter.SingleToInt32Bits(expected[index]));
            }

            return;
        }

        double[] doubles = [-0D, double.PositiveInfinity, double.NegativeInfinity, double.NaN];
        for (var index = 0; index < count; index++)
        {
            var value = (double)actual[index]!;
            if (double.IsNaN(doubles[index]))
            {
                await Assert.That(double.IsNaN(value)).IsTrue();
                continue;
            }

            await Assert.That(BitConverter.DoubleToInt64Bits(value)).IsEqualTo(BitConverter.DoubleToInt64Bits(doubles[index]));
        }
    }

    /// <summary>Decimal significands and scales remain exact ORC decimal values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExactDecimals()
    {
        const int count = 3;
        const int scale = 2;
        const int structKind = 12;
        const int decimalKind = 14;
        const int dataKind = 1;
        const int scaleKind = 5;
        await using var stream = OrcFixture.Create(
            count,
            [(structKind, [1], ["v"]), (decimalKind, [], [])],
            [(1, dataKind, [0x02, 1, 0]), (1, scaleKind, [0, 0, 0x04])],
            [(0, 0), (0, 0)]);
        var actual = await ReadValuesAsync(stream, count);
        await Assert.That(actual[0]).IsEqualTo(new OrcDecimal(BigInteger.One, scale));
        await Assert.That(actual[1]).IsEqualTo(new OrcDecimal(BigInteger.MinusOne, scale));
        await Assert.That(actual[count - 1]).IsEqualTo(new OrcDecimal(BigInteger.Zero, scale));
    }

    /// <summary>Reads and copies a single small stripe's batch while checking its shape.</summary>
    /// <param name="stream">Fixture stream.</param>
    /// <param name="count">Expected row count.</param>
    /// <returns>The first batch column.</returns>
    private static async Task<object?[]> ReadValuesAsync(Stream stream, int count)
    {
        await using var cursor = OrcFile.ReadBatchesAsync(stream).GetAsyncEnumerator();
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        var batch = cursor.Current;
        await Assert.That(batch.RowCount).IsEqualTo(count);
        await Assert.That(batch.Offset).IsEqualTo(0UL);
        var values = batch.GetColumn(0).ToArray();
        await Assert.That(values.Length).IsEqualTo(count);
        await Assert.That(await cursor.MoveNextAsync()).IsFalse();
        return values;
    }

    /// <summary>Encodes a short signed RLEv1 literal run.</summary>
    /// <param name="values">Signed integer values.</param>
    /// <returns>ORC DATA stream.</returns>
    private static byte[] EncodeSigned(long[] values)
    {
        const int shift = 7;
        const byte continuation = 128;
        using var output = new MemoryStream();
        output.WriteByte(unchecked((byte)-values.Length));
        foreach (var value in values)
        {
            var encoded = unchecked((ulong)((value << 1) ^ (value >> 63)));
            while (encoded >= continuation)
            {
                output.WriteByte((byte)((encoded & (continuation - 1)) | continuation));
                encoded >>= shift;
            }

            output.WriteByte((byte)encoded);
        }

        return output.ToArray();
    }
}
