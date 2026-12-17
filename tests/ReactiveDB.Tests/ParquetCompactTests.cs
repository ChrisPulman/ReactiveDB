// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Compact metadata wire contracts.</summary>
public sealed class ParquetCompactTests
{
    /// <summary>Hostile nesting count.</summary>
    private const int DeepCount = 40;

    /// <summary>Reads explicit signed values and preserves the cursor.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WireValues()
    {
        var offset = 0;
        var result = ParquetCompact.Read(Convert.FromHexString("111213FF140100"), ref offset);
        await Assert.That((bool)result[1]).IsTrue();
        await Assert.That((bool)result[2]).IsFalse();
        await Assert.That(result[3]).IsEqualTo(-1);
        await Assert.That(result[4]).IsEqualTo(-1);
    }

    /// <summary>Rejects truncated input.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Truncated() => await Assert.That(static () => ReadInvalid()).Throws<FormatException>();

    /// <summary>Exercises all compact value shapes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Shapes()
    {
        foreach (var hex in new[]
        {
            "00",
            "150300",
            "160300",
            "17000000000000F03F00",
            "1802616200",
            "1921010200",
            "19120200",
            "1A25020400",
            "1C15020000",
            "1B0115020400",
            "1B0000",
            "19F50000",
            "05020000",
            "190500",
        })
        {
            var offset = 0;
            var data = Convert.FromHexString(hex);
            var value = ParquetCompact.Read(data, ref offset);
            await Assert.That(offset).IsEqualTo(data.Length);
            await Assert.That(value).IsNotNull();
        }
    }

    /// <summary>Rejects hostile compact wire fixtures.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Malformed()
    {
        foreach (var hex in new[]
        {
            string.Empty,
            "10",
            "0500",
            "05FFFF03",
            "1D",
            "190103",
            "191103",
            "15FFFFFFFFFF",
            "158080808080",
            string.Concat(Enumerable.Repeat("1C", DeepCount)),
            "14FFFF07",
            "16FFFFFFFFFFFFFFFFFF02",
            "18FFFFFFFF0F",
            "180201",
            "19F5808040",
            "1B011500",
            "1700",
        })
        {
            await Assert.That(() => ReadHex(hex)).Throws<FormatException>();
        }
    }

    /// <summary>Reads a fixture.</summary>
    /// <param name="hex">Wire fixture.</param>
    private static void ReadHex(string hex)
    {
        var offset = 0;
        _ = ParquetCompact.Read(Convert.FromHexString(hex), ref offset);
    }

    /// <summary>Invokes a truncated value.</summary>
    private static void ReadInvalid()
    {
        var offset = 0;
        _ = ParquetCompact.Read([0x15], ref offset);
    }
}
