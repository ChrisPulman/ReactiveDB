// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks indexed discovery validates block envelopes without decoding their payloads.</summary>
public sealed class AvroIndexMalformedTests
{
    /// <summary>Avro synchronization-marker width.</summary>
    private const int SyncLength = 16;

    /// <summary>Varint payload bits.</summary>
    private const int PayloadBits = 7;

    /// <summary>Varint continuation flag.</summary>
    private const ulong Continuation = 128;

    /// <summary>Varint payload mask.</summary>
    private const ulong PayloadMask = 127;

    /// <summary>Sign bit position of a signed long.</summary>
    private const int SignShift = 63;

    /// <summary>Rejects invalid counts and encoded payload sizes in an otherwise valid container.</summary>
    /// <param name="count">Whether to replace the count rather than payload-length prefix.</param>
    /// <param name="value">Invalid signed prefix value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true, 0L)]
    [Arguments(true, -1L)]
    [Arguments(true, long.MaxValue)]
    [Arguments(false, -1L)]
    [Arguments(false, long.MaxValue)]
    public async Task InvalidBlockPrefixesAreRejected(bool count, long value)
    {
        await using var original = await AvroIndexFixture.OpenAsync();
        var index = await AvroFile.ReadIndexAsync(original);
        var block = index.Blocks[0];
        var bytes = original.ToArray();
        var offset = count ? checked((int)block.Offset) : checked((int)block.PayloadOffset - 1);
        var encoded = Encode(value);
        byte[] mutated = [.. bytes.AsSpan(0, offset), .. encoded, .. bytes.AsSpan(offset + 1)];
        await using var source = new MemoryStream(mutated);
        await Assert.That(async () => await AvroFile.ReadIndexAsync(source)).Throws<InvalidDataException>();
        await Assert.That(source.CanRead).IsTrue();
    }

    /// <summary>Rejects corrupted magic or a complete but mismatching block synchronization marker.</summary>
    /// <param name="magic">Whether to corrupt the magic instead of synchronization bytes.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task InvalidMagicAndSyncAreRejected(bool magic)
    {
        await using var original = await AvroIndexFixture.OpenAsync();
        var index = await AvroFile.ReadIndexAsync(original);
        var block = index.Blocks[0];
        var bytes = original.ToArray();
        var offset = magic ? 0 : checked((int)block.PayloadOffset + block.PayloadLength);
        bytes[offset] ^= 1;
        await using var source = new MemoryStream(bytes);
        await Assert.That(async () => await AvroFile.ReadIndexAsync(source)).Throws<InvalidDataException>();
    }

    /// <summary>Truncated block payloads and synchronization markers report end of stream.</summary>
    /// <param name="marker">Whether truncation occurs in the synchronization marker.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task TruncatedBlockIsNotAccepted(bool marker)
    {
        await using var original = await AvroIndexFixture.OpenAsync();
        var index = await AvroFile.ReadIndexAsync(original);
        var block = index.Blocks[0];
        var length = checked((int)block.PayloadOffset + block.PayloadLength + (marker ? SyncLength : 0) - 1);
        await using var source = new MemoryStream(original.ToArray()[..length]);
        await Assert.That(async () => await AvroFile.ReadIndexAsync(source)).Throws<EndOfStreamException>();
    }

    /// <summary>Independently encodes an Avro signed long prefix.</summary>
    /// <param name="value">Signed prefix.</param>
    /// <returns>Zigzag base-128 bytes.</returns>
    private static byte[] Encode(long value)
    {
        var result = new List<byte>();
        var encoded = (ulong)((value << 1) ^ (value >> SignShift));
        while (encoded >= Continuation)
        {
            result.Add((byte)((encoded & PayloadMask) | Continuation));
            encoded >>= PayloadBits;
        }

        result.Add((byte)encoded);
        return [.. result];
    }
}
