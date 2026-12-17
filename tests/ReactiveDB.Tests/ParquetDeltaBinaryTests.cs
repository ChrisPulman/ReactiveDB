// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Delta codec fixtures.</summary>
public sealed class ParquetDeltaBinaryTests
{
    /// <summary>Malformed stream fixtures.</summary>
    private static readonly byte[][] Invalid = [[0, 1, 0],
        [128, 128, 128, 1, 1, 0],
        [1, 1, 0],
        [128, 1, 0, 0],
        [128, 1, 129, 1, 0],
        [128, 1, 3, 0],
        [128, 1, 8, 0],
        [128, 1, 4, 255, 255, 255, 255, 15],
        [255, 255, 255, 255, 255, 255, 255, 255, 255, 2],
        [128, 1, 4, 2, 0, 0, 65, 0, 0, 0],
        [128, 1, 4, 2, 0, 0, 33, 0, 0, 0]];

    /// <summary>Physical widths.</summary>
    private static readonly bool[] Modes = [false, true];

    /// <summary>Boundary counts.</summary>
    private static readonly int[] Sizes = [0, 1, 2, 33, 129, 300];

    /// <summary>Fixture values.</summary>
    private static readonly long[] Expected = [1, 2, 3];

    /// <summary>Checks integer wrapping and partial blocks.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RoundTrip()
    {
        foreach (var narrow in Modes)
        {
            foreach (var size in Sizes)
            {
                var values = new long[size];
                for (var i = 0; i < size; i++)
                {
                    values[i] = narrow ? unchecked((i * i) ^ int.MaxValue) : unchecked((i * (long)i) ^ long.MaxValue);
                }

                var encoded = ParquetDeltaBinary.Encode(values, narrow);
                var decoded = ParquetDeltaBinary.Decode(encoded, out var consumed, narrow);
                await Assert.That(decoded.SequenceEqual(values)).IsTrue();
                await Assert.That(consumed).IsEqualTo(encoded.Length);
            }
        }
    }

    /// <summary>Rejects truncated input at every byte boundary.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task Truncation()
    {
        var encoded = ParquetDeltaBinary.Encode([0, long.MinValue, long.MaxValue, 1]);
        for (var i = 0; i < encoded.Length; i++)
        {
            var prefix = encoded[..i];
            await Assert.That(() => ParquetDeltaBinary.Decode(prefix, out _)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Reads the documented increasing fixture and exposes following bytes.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task Fixture()
    {
        byte[] fixture = [128, 1, 4, 3, 2, 2, 0, 0, 0, 0, 255];
        var values = ParquetDeltaBinary.Decode(fixture, out var consumed);
        await Assert.That(values.SequenceEqual(Expected)).IsTrue();
        await Assert.That(consumed).IsEqualTo(fixture.Length - 1);
    }

    /// <summary>Rejects malformed dimensions and widths.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task InvalidHeaders()
    {
        foreach (var bytes in Invalid)
        {
            await Assert.That(() => ParquetDeltaBinary.Decode(bytes, out _, true)).Throws<InvalidDataException>();
        }
    }
}
