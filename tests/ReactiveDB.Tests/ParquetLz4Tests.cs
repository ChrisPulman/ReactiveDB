// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Raw block fixtures.</summary>
public sealed class ParquetLz4Tests
{
    /// <summary>Fixture length.</summary>
    private const int Fixture15 = 15;

    /// <summary>Fixture length.</summary>
    private const int Fixture270 = 270;

    /// <summary>Fixture length.</summary>
    private const int Fixture526 = 526;

    /// <summary>Fixture length.</summary>
    private const int Fixture13 = 13;

    /// <summary>Fixture length.</summary>
    private const int Fixture20 = 20;

    /// <summary>Checks literal lengths and roundtrips.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Roundtrip()
    {
        foreach (var length in new[] { 0, 1, Fixture13, Fixture15, Fixture270, Fixture526 })
        {
            var data = new byte[length];
            for (var index = 0; index < data.Length; index++)
            {
                data[index] = (byte)index;
            }

            await Assert.That(ParquetLz4.Decompress(ParquetLz4.Compress(data), length)).IsEquivalentTo(data);
        }

        var shortRun = new byte[Fixture13];
        await Assert.That(ParquetLz4.Decompress(ParquetLz4.Compress(shortRun), shortRun.Length)).IsEquivalentTo(shortRun);
        var run = new byte[Fixture526];
        var encoded = ParquetLz4.Compress(run);
        await Assert.That(encoded.Length < run.Length).IsTrue();
        await Assert.That(ParquetLz4.Decompress(encoded, run.Length)).IsEquivalentTo(run);
        await Assert.That(ParquetLz4.Decompress(Convert.FromHexString("13610100506263646566"), Fixture13)).IsEquivalentTo("aaaaaaaabcdef"u8.ToArray());
    }

    /// <summary>Copies an overlapping pattern with a final partial repeat.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RepeatedPattern()
    {
        var block = Convert.FromHexString("336162630300503132333435");
        var expected = "abcabcabca12345"u8.ToArray();
        await Assert.That(ParquetLz4.Decompress(block, expected.Length).AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks malformed blocks.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var hex in new[] { string.Empty, "10", "00", "0000", "000000", "000100", "F0", "F0FF", "F0FFFF", "1061010000", "1F610100FF", "1F610100", "1061", "10610100" })
        {
            await Assert.That(() => ParquetLz4.Decompress(Convert.FromHexString(hex), Fixture20)).Throws<FormatException>();
        }

        await Assert.That(static () => ParquetLz4.Decompress([0x10, 0x61], 0)).Throws<FormatException>();
        await Assert.That(static () => ParquetLz4.Compress(null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => ParquetLz4.Decompress(null!, 0)).Throws<ArgumentNullException>();
        await Assert.That(static () => ParquetLz4.Decompress([], -1)).Throws<ArgumentOutOfRangeException>();
    }
}
