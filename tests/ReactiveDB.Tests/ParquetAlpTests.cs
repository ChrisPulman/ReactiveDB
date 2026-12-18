// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Independent ALP wire fixtures.</summary>
public sealed class ParquetAlpTests
{
    /// <summary>Binary32 physical type.</summary>
    private const string FloatType = "FLOAT";

    /// <summary>Binary64 physical type.</summary>
    private const string DoubleType = "DOUBLE";

    /// <summary>Wire fixture constant 2.</summary>
    private const int Wire2 = 2;

    /// <summary>Wire fixture constant 3.</summary>
    private const int Wire3 = 3;

    /// <summary>Wire fixture constant 4.</summary>
    private const int Wire4 = 4;

    /// <summary>Wire fixture constant 5.</summary>
    private const int Wire5 = 5;

    /// <summary>Wire fixture constant 7.</summary>
    private const int Wire7 = 7;

    /// <summary>Wire fixture constant 11.</summary>
    private const int Wire11 = 11;

    /// <summary>Wire fixture constant 12.</summary>
    private const int Wire12 = 12;

    /// <summary>Wire fixture constant 13.</summary>
    private const int Wire13 = 13;

    /// <summary>Wire fixture constant 16.</summary>
    private const int Wire16 = 16;

    /// <summary>Wire fixture constant 19.</summary>
    private const int Wire19 = 19;

    /// <summary>Wire fixture constant 20.</summary>
    private const int Wire20 = 20;

    /// <summary>Wire fixture constant 33.</summary>
    private const int Wire33 = 33;

    /// <summary>Expected packed values.</summary>
    private static readonly object[] ExpectedSingle = [5F, 6F];

    /// <summary>Expected decimal values.</summary>
    private static readonly object[] ExpectedDouble = [1.5, 1.5];

    /// <summary>Checks zero-width and packed vectors in both physical precisions.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Wire()
    {
        byte[] single = [0, 0, Wire3, Wire2, 0, 0, 0, Wire4, 0, 0, 0, 0, 0, 0, 0, Wire5, 0, 0, 0, 1, Wire2];
        await Assert.That(ParquetAlp.Decode(FloatType, single, Wire2)).IsEquivalentTo(ExpectedSingle);
        byte[] page = [0x15, 0, 0x15, (byte)(single.Length * Wire2), 0x15, (byte)(single.Length * Wire2), 0x2c, 0x15, Wire4, 0x15, Wire20, 0x15, 6, 0x15, 6, 0, 0, .. single];
        var pageValues = ParquetPages.Decode(page, FloatType, 0, false, 0, Wire2, default);
        await Assert.That(pageValues.Length).IsEqualTo(Wire2);
        await Assert.That(pageValues[0]).IsEqualTo(ExpectedSingle[0]);
        await Assert.That(pageValues[1]).IsEqualTo(ExpectedSingle[1]);
        byte[] doubles = [0, 0, Wire3, Wire2, 0, 0, 0, Wire4, 0, 0, 0, 1, 0, 0, 0, 15, 0, 0, 0, 0, 0, 0, 0, 0];
        await Assert.That(ParquetAlp.Decode(DoubleType, doubles, Wire2)).IsEquivalentTo(ExpectedDouble);
        await Assert.That(ParquetAlp.Decode(FloatType, [0, 0, Wire3, 0, 0, 0, 0], 0)).IsEmpty();
    }

    /// <summary>Checks exception payload fidelity and invalid vector fields.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Exceptions()
    {
        const int valueOffset = 22;
        const int nanBits = unchecked((int)0xFFC0DEAD);
        byte[] fixture = [0, 0, Wire3, 1, 0, 0, 0, Wire4, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0xAD, 0xDE, 0xC0, 0xFF];
        await Assert.That(BitConverter.SingleToInt32Bits((float)ParquetAlp.Decode(FloatType, fixture, 1)[0])).IsEqualTo(nanBits);
        foreach (var mutation in new (int Offset, byte Value)[]
        {
            (0, 1), (1, 1), (Wire2, Wire2), (Wire2, Wire16), (Wire3, Wire2), (Wire7, Wire5),
            (Wire11, Wire11), (Wire12, 1), (Wire13, Wire2), (Wire19, Wire33), (Wire20, 1),
        })
        {
            var invalid = (byte[])fixture.Clone();
            invalid[mutation.Offset] = mutation.Value;
            await Assert.That(() => ParquetAlp.Decode(FloatType, invalid, 1)).Throws<FormatException>();
        }

        fixture[valueOffset] = 0;
        await Assert.That(ParquetAlp.Decode(FloatType, fixture, 1).Length).IsEqualTo(1);
        await Assert.That(static () => ParquetAlp.Decode(FloatType, [0, 0, Wire3, 0, 0, 0, 0, 0], 0)).Throws<FormatException>();
    }

    /// <summary>Covers multiple vectors and binary64 exception bits without external files.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task MultipleVectorsAndDoubleException()
    {
        const int count = 9;
        const int vectorBytes = 13;
        const int firstOffset = 8;
        const int secondOffset = firstOffset + vectorBytes;
        const long bits = -2_250_843_415_974_143L;
        byte[] vector = [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
        byte[] page = [0, 0, Wire3, count, 0, 0, 0, firstOffset, 0, 0, 0, secondOffset, 0, 0, 0, .. vector, .. vector];
        var values = ParquetAlp.Decode(DoubleType, page, count);
        await Assert.That(values.Length).IsEqualTo(count);
        await Assert.That((double)values[firstOffset - 1]).IsEqualTo(0D);
        await Assert.That((double)values[firstOffset]).IsEqualTo(0D);
        byte[] exceptional = [0, 0, Wire3, 1, 0, 0, 0, Wire4, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x01, 0xEF, 0xBE, 0xAD, 0xDE, 0x00, 0xF8, 0xFF];
        var decoded = ParquetAlp.Decode(DoubleType, exceptional, 1);
        await Assert.That(BitConverter.DoubleToInt64Bits((double)decoded[0])).IsEqualTo(bits);
    }

    /// <summary>Checks an optional external independently generated file.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task External()
    {
        var path = Environment.GetEnvironmentVariable("REACTIVEDB_ALP_FIXTURE");
        if (path is null)
        {
            return;
        }

        await using var stream = File.OpenRead(path);
        await foreach (var row in Parquet.ReadAsync(stream, default))
        {
            foreach (var suffix in new[] { "1024", "4096", "32" })
            {
                foreach (var type in new[] { "float", "double" })
                {
                    var expected = row[$"{type}_plain"];
                    var actual = row[$"{type}_alp_{suffix}"];
                    if (expected is null)
                    {
                        await Assert.That(actual).IsNull();
                    }
                    else if (expected is float value)
                    {
                        await Assert.That(BitConverter.SingleToInt32Bits((float)actual!)).IsEqualTo(BitConverter.SingleToInt32Bits(value));
                    }
                    else
                    {
                        await Assert.That(BitConverter.DoubleToInt64Bits((double)actual!)).IsEqualTo(BitConverter.DoubleToInt64Bits((double)expected));
                    }
                }
            }
        }
    }

    /// <summary>Rejects incomplete vectors and bad headers.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        await Assert.That(static () => ParquetAlp.Decode(null!, [], 0)).Throws<ArgumentNullException>();
        await Assert.That(static () => ParquetAlp.Decode(FloatType, null!, 0)).Throws<ArgumentNullException>();
        await Assert.That(static () => ParquetAlp.Decode(FloatType, [], -1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => ParquetAlp.Decode("INT32", [], 0)).Throws<FormatException>();
        byte[] fixture = [0, 0, Wire3, 1, 0, 0, 0, Wire4, 0, 0, 0, 0, 0, 0, 0, Wire5, 0, 0, 0, 0];
        for (var length = 0; length < fixture.Length; length++)
        {
            var truncated = fixture[..length];
            await Assert.That(() => ParquetAlp.Decode(FloatType, truncated, 1)).Throws<FormatException>();
        }
    }
}
