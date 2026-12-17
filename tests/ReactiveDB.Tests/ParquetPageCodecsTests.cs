// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace ReactiveDB.Tests;

/// <summary>Independent compression page fixtures.</summary>
public sealed class ParquetPageCodecsTests
{
    /// <summary>Physical integer type.</summary>
    private const string IntegerType = "INT32";

    /// <summary>Raw block codec.</summary>
    private const int RawCodec = 7;

    /// <summary>Brotli codec.</summary>
    private const int BrotliCodec = 4;

    /// <summary>Fixture value.</summary>
    private const int ExpectedValue = 42;

    /// <summary>Reads a literal raw block.</summary>
    /// <returns>Assertion task.</returns>
    [Test]
    public async Task ReadsRawBlock()
    {
        var page = Convert.FromHexString("15001508150A2C15021500150615060000402A000000");
        await Assert.That(ParquetPages.Decode(page, IntegerType, 0, false, RawCodec, 1, default)[0]).IsEqualTo(ExpectedValue);
    }

    /// <summary>Reads an uncompressed Brotli meta block.</summary>
    /// <returns>Assertion task.</returns>
    [Test]
    public async Task ReadsBrotliBlock()
    {
        var page = Convert.FromHexString("1500150815102C150215001506150600008B01802A00000003");
        await Assert.That(ParquetPages.Decode(page, IntegerType, 0, false, BrotliCodec, 1, default)[0]).IsEqualTo(ExpectedValue);
    }

    /// <summary>Normalizes broken streams and rejects unsupported codecs.</summary>
    /// <param name="codec">Codec identifier.</param>
    /// <returns>Assertion task.</returns>
    [Test]
    [Arguments(4)]
    [Arguments(7)]
    [Arguments(5)]
    [Arguments(6)]
    public async Task RejectsInvalidBlock(int codec)
    {
        var page = Convert.FromHexString("1500150815022C15021500150615060000FF");
        await Assert.That(() => ParquetPages.Decode(page, IntegerType, 0, false, codec, 1, default)).Throws<FormatException>();
    }
}
