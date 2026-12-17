// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Hybrid byte fixtures, round trips, and malformed bounds.</summary>
public sealed class ParquetRleTests
{
    /// <summary>Fixture value 0x88.</summary>
    private const int Fixture0x88 = 0x88;

    /// <summary>Fixture value 0xc6.</summary>
    private const int Fixture0xc6 = 0xc6;

    /// <summary>Fixture value 0xfa.</summary>
    private const int Fixture0xfa = 0xfa;

    /// <summary>Fixture value 128.</summary>
    private const int Fixture128 = 128;

    /// <summary>Fixture value 15.</summary>
    private const int Fixture15 = 15;

    /// <summary>Fixture value 16.</summary>
    private const int Fixture16 = 16;

    /// <summary>Fixture value 2.</summary>
    private const int Fixture2 = 2;

    /// <summary>Fixture value 255.</summary>
    private const int Fixture255 = 255;

    /// <summary>Fixture value 3.</summary>
    private const int Fixture3 = 3;

    /// <summary>Fixture value 32.</summary>
    private const int Fixture32 = 32;

    /// <summary>Fixture value 33.</summary>
    private const int Fixture33 = 33;

    /// <summary>Fixture value 4.</summary>
    private const int Fixture4 = 4;

    /// <summary>Fixture value 5.</summary>
    private const int Fixture5 = 5;

    /// <summary>Fixture value 5U.</summary>
    private const uint Fixture5U = 5U;

    /// <summary>Fixture value 6.</summary>
    private const int Fixture6 = 6;

    /// <summary>Fixture value 7.</summary>
    private const int Fixture7 = 7;

    /// <summary>Fixture value 70.</summary>
    private const int Fixture70 = 70;

    /// <summary>Fixture value 8.</summary>
    private const int Fixture8 = 8;

    /// <summary>Checks the specification's three bit fixture.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Fixture()
    {
        uint[] values = [0, 1, Fixture2, Fixture3, Fixture4, Fixture5, Fixture6, Fixture7];
        await Assert.That(ParquetRle.Encode(values, Fixture3).SequenceEqual<byte>([Fixture3, Fixture0x88, Fixture0xc6, Fixture0xfa])).IsTrue();
        await Assert.That(ParquetRle.Decode([Fixture3, Fixture0x88, Fixture0xc6, Fixture0xfa], Fixture3, Fixture8).SequenceEqual(values)).IsTrue();
        await Assert.That(ParquetRle.Encode(Repeated(Fixture5U, Fixture8), Fixture3).SequenceEqual<byte>([Fixture16, Fixture5])).IsTrue();
    }

    /// <summary>Exercises every supported width and both framing forms.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RoundTrips()
    {
        for (var width = 0; width <= Fixture32; width++)
        {
            var max = width == 0 ? 0 : uint.MaxValue >> (Fixture32 - width);
            uint[] values = [.. Repeated(max, Fixture70), 0, max, 0, max, 0, max, 0, max, max, 0];
            foreach (var prefix in new[] { false, true })
            {
                await Assert.That(ParquetRle.Decode(ParquetRle.Encode(values, width, prefix), width, values.Length, prefix).SequenceEqual(values)).IsTrue();
                await Assert.That(ParquetRle.Decode(ParquetRle.Encode([], width, prefix), width, 0, prefix).Length).IsEqualTo(0);
            }
        }

        await Assert.That(ParquetRle.Decode([Fixture3, Fixture255], 1, 1)[0]).IsEqualTo(1U);
    }

    /// <summary>Checks argument validation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Arguments()
    {
        await Assert.That(static () => ParquetRle.Encode(null!, 1)).Throws<ArgumentNullException>();
        await Assert.That(static () => ParquetRle.Decode(null!, 1, 0)).Throws<ArgumentNullException>();
        await Assert.That(static () => ParquetRle.Encode([], -1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => ParquetRle.Decode([], Fixture33, 0)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => ParquetRle.Decode([], 1, -1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => ParquetRle.Encode([1], 0)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => ParquetRle.Encode([Fixture8], Fixture3)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Rejects malformed streams.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Malformed()
    {
        foreach (var bytes in new byte[][]
        {
            [], [Fixture128], [Fixture128, Fixture128, Fixture128, Fixture128, Fixture16], [0], [1], [Fixture4, 0],
            [Fixture2], [Fixture2, Fixture8], [Fixture3], [Fixture5, 0, 0, 0, 0, 0, 0],
            [Fixture255, Fixture255, Fixture255, Fixture255, Fixture15],
        })
        {
            await Assert.That(() => ParquetRle.Decode(bytes, Fixture3, 1)).Throws<InvalidDataException>();
        }

        await Assert.That(static () => ParquetRle.Decode([Fixture2, 0, 0], Fixture3, 1)).Throws<InvalidDataException>();
        await Assert.That(static () => ParquetRle.Decode([], Fixture3, 0, true)).Throws<InvalidDataException>();
        await Assert.That(static () => ParquetRle.Decode([1, 0, 0, 0], Fixture3, 0, true)).Throws<InvalidDataException>();
    }

    /// <summary>Builds repeated input values.</summary>
    /// <param name="value">Repeated value.</param>
    /// <param name="count">Value count.</param>
    /// <returns>Repeated input.</returns>
    private static uint[] Repeated(uint value, int count)
    {
        var values = new uint[count];
        Array.Fill(values, value);
        return values;
    }
}
