// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks delta byte array reconstruction.</summary>
public sealed class ParquetDeltaBytesTests
{
    /// <summary>Variable byte array physical type.</summary>
    private const string BytesType = "BYTE_ARRAY";

    /// <summary>Prefix encoding identifier.</summary>
    private const int PrefixEncoding = 7;

    /// <summary>Unsigned zigzag scale.</summary>
    private const int ZigzagScale = 2;

    /// <summary>Decodes both byte array encodings.</summary>
    /// <param name="prefix">Prefix mode.</param>
    /// <returns>Assertion task.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Decodes(bool prefix)
    {
        byte[] data = [.. prefix ? ParquetDeltaBinary.Encode([0, 1], true) : Array.Empty<byte>(), .. ParquetDeltaBinary.Encode([1, 1], true), 65, 66];
        var values = ParquetDeltaBytes.Decode(BytesType, data, ZigzagScale, 0, prefix);
        await Assert.That(Convert.ToHexString((byte[])values[1])).IsEqualTo(prefix ? "4142" : "42");
    }

    /// <summary>Rejects an invalid physical type.</summary>
    /// <returns>Assertion task.</returns>
    [Test]
    public async Task RejectsType() => await Assert.That(static () => ParquetDeltaBytes.Decode("INT32", [], 0, 0, false)).Throws<FormatException>();

    /// <summary>Rejects malformed lengths and prefixes.</summary>
    /// <param name="prefix">Prefix value.</param>
    /// <param name="length">Suffix length.</param>
    /// <param name="width">Fixed width.</param>
    /// <returns>Assertion task.</returns>
    [Test]
    [Arguments(-1, 1, 1)]
    [Arguments(1, 1, 1)]
    [Arguments(0, -1, 1)]
    [Arguments(0, 2, 1)]
    [Arguments(0, 0, 1)]
    public async Task RejectsMalformed(int prefix, int length, int width)
    {
        byte[] data = [.. ParquetDeltaBinary.Encode([prefix], true), .. ParquetDeltaBinary.Encode([length], true), 65];
        await Assert.That(() => ParquetDeltaBytes.Decode("FIXED_LEN_BYTE_ARRAY", data, 1, width, true)).Throws<FormatException>();
    }

    /// <summary>Checks fixed width reconstruction.</summary>
    /// <returns>Assertion task.</returns>
    [Test]
    public async Task FixedWidth()
    {
        byte[] data = [.. ParquetDeltaBinary.Encode([0], true), .. ParquetDeltaBinary.Encode([1], true), 65];
        var values = ParquetDeltaBytes.Decode("FIXED_LEN_BYTE_ARRAY", data, 1, 1, true);
        await Assert.That(values.Length).IsEqualTo(1);
    }

    /// <summary>Checks empty values.</summary>
    /// <returns>Assertion task.</returns>
    [Test]
    public async Task Empty()
    {
        var values = ParquetDeltaBytes.Decode(BytesType, ParquetDeltaBinary.Encode([], true), 0, 0, false);
        await Assert.That(values.Length).IsEqualTo(0);
    }

    /// <summary>Rejects short counts and extra bytes.</summary>
    /// <param name="prefixCount">Prefix count.</param>
    /// <param name="lengthCount">Length count.</param>
    /// <returns>Assertion task.</returns>
    [Test]
    [Arguments(0, 1)]
    [Arguments(1, 0)]
    [Arguments(1, 1)]
    public async Task RejectsCounts(int prefixCount, int lengthCount)
    {
        byte[] data = [.. ParquetDeltaBinary.Encode(new long[prefixCount], true), .. ParquetDeltaBinary.Encode(new long[lengthCount], true), 65];
        await Assert.That(() => ParquetDeltaBytes.Decode(BytesType, data, 1, 0, true)).Throws<FormatException>();
    }

    /// <summary>Reads delta byte arrays through physical page dispatch.</summary>
    /// <param name="encoding">Physical encoding identifier.</param>
    /// <returns>Assertion task.</returns>
    [Test]
    [Arguments(6)]
    [Arguments(7)]
    public async Task ReadsPage(int encoding)
    {
        byte[] body = [.. encoding == PrefixEncoding ? ParquetDeltaBinary.Encode([0], true) : Array.Empty<byte>(), .. ParquetDeltaBinary.Encode([1], true), 65];
        byte[] page = [0x15, 0, 0x15, (byte)(body.Length * ZigzagScale), 0x15, (byte)(body.Length * ZigzagScale), 0x2c, 0x15, 2, 0x15, (byte)(encoding * ZigzagScale), 0x15, 6, 0x15, 6, 0, 0, .. body];
        var values = ParquetPages.Decode(page, BytesType, 0, false, 0, 1, default);
        await Assert.That(Convert.ToHexString((byte[])values[0]!)).IsEqualTo("41");
    }
}
