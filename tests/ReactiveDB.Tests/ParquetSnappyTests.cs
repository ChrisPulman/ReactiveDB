// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Raw Snappy fixtures and malformed block bounds.</summary>
public sealed class ParquetSnappyTests
{
    /// <summary>Checks every tag type and overlapping expansion.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Fixtures()
    {
        const int bound = 1024;
        await Assert.That(ParquetSnappy.Decompress(Convert.FromHexString("00"), 0)).IsEmpty();
        await Assert.That(ParquetSnappy.Decompress(Convert.FromHexString("8080808000"), 0)).IsEmpty();
        await Assert.That(Encoding.ASCII.GetString(ParquetSnappy.Decompress(Convert.FromHexString("07087861620102"), bound))).IsEqualTo("xababab");
        await Assert.That(Encoding.ASCII.GetString(ParquetSnappy.Decompress(Convert.FromHexString("0500410E0100"), bound))).IsEqualTo("AAAAA");
        await Assert.That(Encoding.ASCII.GetString(ParquetSnappy.Decompress(Convert.FromHexString("0500410F01000000"), bound))).IsEqualTo("AAAAA");
    }

    /// <summary>Checks all extended literal widths and high offset bits.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ExtendedFixtures()
    {
        const int literalSize = 61;
        foreach (var header in new[] { "3DF03C", "3DF43C00", "3DF83C0000", "3DFC3C000000" })
        {
            var prefix = Convert.FromHexString(header);
            var encoded = new byte[prefix.Length + literalSize];
            prefix.CopyTo(encoded, 0);
            encoded.AsSpan(prefix.Length).Fill((byte)'*');
            await Assert.That(Encoding.ASCII.GetString(ParquetSnappy.Decompress(encoded, literalSize))).IsEqualTo(new('*', literalSize));
        }

        const int encodedSize = 262;
        const int prefixSize = 4;
        const int literalLength = 256;
        const int outputLength = 261;
        var block = new byte[encodedSize];
        Convert.FromHexString("8502F0FF").CopyTo(block, 0);
        block.AsSpan(prefixSize, literalLength).Fill((byte)'A');
        Convert.FromHexString("2500").CopyTo(block, prefixSize + literalLength);
        await Assert.That(Encoding.ASCII.GetString(ParquetSnappy.Decompress(block, outputLength))).IsEqualTo(new('A', outputLength));
    }

    /// <summary>Rejects truncated headers, bad lengths and invalid backreferences.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        const int bound = 1024;
        string[] malformed =
        [
            string.Empty, "80", "8080808010", "8080808080", "01", "000041", "01044142", "0100", "01F0", "01F400", "01F80000", "01FC000000",
            "01FCFFFFFFFF", "0101", "010200", "0103000000", "01020000", "01020100", "0200410E0100", "020041020200", "0200410300000080"
        ];
        foreach (var input in malformed)
        {
            await Assert.That(() => ParquetSnappy.Decompress(Convert.FromHexString(input), bound)).Throws<FormatException>();
        }

        await Assert.That(static () => ParquetSnappy.Decompress(Convert.FromHexString("02"), 1)).Throws<FormatException>();
        await Assert.That(static () => ParquetSnappy.Decompress(null!, 1)).Throws<ArgumentNullException>();
        await Assert.That(static () => ParquetSnappy.Decompress(Convert.FromHexString("00"), -1)).Throws<ArgumentOutOfRangeException>();
    }
}
