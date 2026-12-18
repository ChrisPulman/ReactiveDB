// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Independent nested level framing fixtures.</summary>
public sealed class ParquetLevelsTests
{
    /// <summary>Fixture value 16_777_217.</summary>
    private const int Fixture16777217 = 16_777_217;

    /// <summary>Fixture value 255.</summary>
    private const int Fixture255 = 255;

    /// <summary>Fixture value 99.</summary>
    private const int Fixture99 = 99;

    /// <summary>Fixture value 65.</summary>
    private const int Fixture65 = 65;

    /// <summary>Fixture value 12.</summary>
    private const int Fixture12 = 12;

    /// <summary>Fixture value 8.</summary>
    private const int Fixture8 = 8;

    /// <summary>Fixture value 4.</summary>
    private const int Fixture4 = 4;

    /// <summary>Fixture value 3.</summary>
    private const int Fixture3 = 3;

    /// <summary>Fixture value 2.</summary>
    private const int Fixture2 = 2;

    /// <summary>Checks every observed definition and repetition maximum.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NestedSections()
    {
        for (var definition = 1; definition <= Fixture8; definition++)
        {
            for (var repetition = 0; repetition <= Math.Min(Fixture3, definition); repetition++)
            {
                byte[] body = repetition == 0 ? [Fixture2, (byte)definition, Fixture99] : [Fixture2, (byte)repetition, Fixture2, (byte)definition, Fixture99];
                var actual = ParquetLevels.DecodeV2(body, 1, repetition, definition, repetition == 0 ? 0 : Fixture2, Fixture2);
                await Assert.That(actual.Definition[0]).IsEqualTo((uint)definition);
                await Assert.That(actual.Repetition[0]).IsEqualTo((uint)repetition);
                await Assert.That(actual.Consumed).IsEqualTo(body.Length - 1);
            }
        }
    }

    /// <summary>Checks independent V1 framing and implicit required levels.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Framing()
    {
        var actual = ParquetLevels.DecodeV1([Fixture2, 0, 0, 0, Fixture2, 1, Fixture2, 0, 0, 0, Fixture2, Fixture8, Fixture99], 1, 1, Fixture8);
        await Assert.That(actual.Consumed).IsEqualTo(Fixture12);
        await Assert.That(actual.Repetition[0]).IsEqualTo(1U);
        await Assert.That(ParquetLevels.DecodeV1([], 0, 0, 0).Consumed).IsEqualTo(0);
        await Assert.That(ParquetLevels.DecodeV2([], 1, 0, 0, 0, 0).Definition[0]).IsEqualTo(0U);
    }

    /// <summary>Rejects malformed framing and schema values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Malformed()
    {
        foreach (var body in new byte[][] { [], [1], [Fixture255, Fixture255, Fixture255, Fixture255], [Fixture2, 0, 0, 0, Fixture2], [Fixture2, 0, 0, 0, Fixture2, Fixture3] })
        {
            await Assert.That(() => ParquetLevels.DecodeV1(body, 1, 0, Fixture2)).Throws<InvalidDataException>();
        }

        await Assert.That(static () => ParquetLevels.DecodeV2([], 1, 0, 0, 1, 0)).Throws<InvalidDataException>();
        await Assert.That(static () => ParquetLevels.DecodeV2([0], 1, 0, 0, 1, 0)).Throws<InvalidDataException>();
        await Assert.That(static () => ParquetLevels.DecodeV2([], 1, 0, 1, 0, -1)).Throws<InvalidDataException>();
        await Assert.That(static () => ParquetLevels.DecodeV1(null!, 1, 0, 0)).Throws<ArgumentNullException>();
        await Assert.That(static () => ParquetLevels.DecodeV1([], -1, 0, 0)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => ParquetLevels.DecodeV1([], Fixture16777217, 0, 0)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => ParquetLevels.DecodeV1([], 0, -1, 0)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => ParquetLevels.DecodeV1([], 0, Fixture65, Fixture65)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => ParquetLevels.DecodeV1([], 0, 0, -1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => ParquetLevels.DecodeV1([], 0, 0, Fixture65)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => ParquetLevels.DecodeV1([], 0, 1, 0)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Accepts packed final padding and preserves continuation levels.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PackedPadding()
    {
        var actual = ParquetLevels.DecodeV2([Fixture3, Fixture255, Fixture3, Fixture255], 1, 1, 1, Fixture2, Fixture2);
        await Assert.That(actual.Repetition[0]).IsEqualTo(1U);
        await Assert.That(actual.Definition[0]).IsEqualTo(1U);
        await Assert.That(ParquetLevels.DecodeV1([0, 0, 0, 0], 0, 0, 1).Consumed).IsEqualTo(Fixture4);
        await Assert.That(ParquetLevels.DecodeV2([], 0, 0, 1, 0, 0).Consumed).IsEqualTo(0);
    }
}
