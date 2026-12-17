// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Parquet gzip page fixtures.</summary>
public sealed class ParquetGzipTests
{
    /// <summary>Decodes a known member and concatenated members.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RoundTrip()
    {
        const int expected = 5;
        var fixture = Convert.FromHexString("1F8B0800000000000003CB48CDC9C9070086A6103605000000");
        await Assert.That(Encoding.ASCII.GetString(ParquetGzip.Decompress(fixture, expected))).IsEqualTo("hello");
        var optional = Convert.FromHexString("1F8B081E00000000000302004142780079002E53CB48CDC9C9070086A6103605000000");
        await Assert.That(Encoding.ASCII.GetString(ParquetGzip.Decompress(optional, expected))).IsEqualTo("hello");
        optional[18] ^= 1;
        await Assert.That(() => ParquetGzip.Decompress(optional, expected)).Throws<InvalidDataException>();
        const int memberCount = 2;
        var pair = new byte[fixture.Length * memberCount];
        fixture.CopyTo(pair, 0);
        fixture.CopyTo(pair, fixture.Length);
        await Assert.That(Encoding.ASCII.GetString(ParquetGzip.Decompress(pair, expected * memberCount))).IsEqualTo("hellohello");
        await Assert.That(ParquetGzip.Decompress(ParquetGzip.Compress([]), 0)).IsEmpty();
        var example = "example"u8.ToArray();
        await Assert.That(ParquetGzip.Decompress(ParquetGzip.Compress(example), example.Length)).IsEquivalentTo(example);
    }

    /// <summary>Checks malformed streams, lengths, and arguments.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        const int expected = 5;
        var fixture = Convert.FromHexString("1F8B0800000000000003CB48CDC9C9070086A6103605000000");
        for (var length = 0; length < fixture.Length; length++)
        {
            var truncated = fixture[..length];
            await Assert.That(() => ParquetGzip.Decompress(truncated, expected)).Throws<InvalidDataException>();
        }

        const int methodOffset = 2;
        const int flagsOffset = 3;
        const int crcOffset = 17;
        const int sizeOffset = 21;
        foreach (var index in new[] { 0, 1, methodOffset, flagsOffset, crcOffset, sizeOffset })
        {
            var corrupt = (byte[])fixture.Clone();
            corrupt[index] ^= byte.MaxValue;
            await Assert.That(() => ParquetGzip.Decompress(corrupt, expected)).Throws<InvalidDataException>();
        }

        await Assert.That(() => ParquetGzip.Decompress(fixture, expected - 1)).Throws<InvalidDataException>();
        await Assert.That(() => ParquetGzip.Decompress(fixture, expected + 1)).Throws<InvalidDataException>();
        await Assert.That(static () => ParquetGzip.Decompress(null!, 0)).Throws<ArgumentNullException>();
        await Assert.That(static () => ParquetGzip.Decompress([], -1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => ParquetGzip.Compress(null!)).Throws<ArgumentNullException>();
    }
}
