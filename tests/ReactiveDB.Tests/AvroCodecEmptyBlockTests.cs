// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks compressed blocks whose null records occupy zero decoded bytes.</summary>
public sealed class AvroCodecEmptyBlockTests
{
    /// <summary>Schema with a single zero-byte field.</summary>
    private const string Schema = """{"type":"record","name":"Empty","fields":[{"name":"value","type":"null"}]}""";

    /// <summary>Input records.</summary>
    private const int RowCount = 5;

    /// <summary>Records per block.</summary>
    private const int BlockRecords = 2;

    /// <summary>Full blocks plus the partial tail.</summary>
    private const int BlockCount = 3;

    /// <summary>Container magic length.</summary>
    private const int MagicLength = 4;

    /// <summary>Synchronization marker length.</summary>
    private const int SyncLength = 16;

    /// <summary>Variable integer continuation bit.</summary>
    private const int Continuation = 128;

    /// <summary>Variable integer payload mask.</summary>
    private const int PayloadMask = 127;

    /// <summary>Bits per variable integer byte.</summary>
    private const int PayloadBits = 7;

    /// <summary>New codecs preserve zero-byte records and block boundaries.</summary>
    /// <param name="codec">Compression format.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(AvroCodec.Snappy)]
    [Arguments(AvroCodec.Zstandard)]
    public async Task CodecRoundTripsNullRecords(AvroCodec codec)
    {
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, Schema, Rows(), codec, BlockRecords, CancellationToken.None);
        await VerifyAsync(stream);
    }

    /// <summary>The existing boolean compression overload preserves the same empty blocks.</summary>
    /// <param name="deflate">Whether legacy deflate is enabled.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task LegacyBooleanRoundTripsNullRecords(bool deflate)
    {
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, Schema, Rows(), deflate, BlockRecords, CancellationToken.None);
        await VerifyAsync(stream);
    }

    /// <summary>Verifies records and independently counts container blocks.</summary>
    /// <param name="stream">Written container.</param>
    /// <returns>Verification completion.</returns>
    private static async Task VerifyAsync(MemoryStream stream)
    {
        stream.Position = 0;
        var rows = await AvroFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        foreach (var row in rows)
        {
            await Assert.That(row.Count).IsEqualTo(1);
            await Assert.That(row["value"]).IsNull();
        }

        var bytes = stream.ToArray();
        var offset = MagicLength;
        for (var entries = ReadLong(bytes, ref offset); entries != 0; entries = ReadLong(bytes, ref offset))
        {
            if (entries < 0)
            {
                entries = -entries;
                _ = ReadLong(bytes, ref offset);
            }

            for (long index = 0; index < entries; index++)
            {
                var keyLength = checked((int)ReadLong(bytes, ref offset));
                offset += keyLength;
                var valueLength = checked((int)ReadLong(bytes, ref offset));
                offset += valueLength;
            }
        }

        offset += SyncLength;
        var blocks = 0;
        long records = 0;
        while (offset < bytes.Length)
        {
            records += ReadLong(bytes, ref offset);
            var length = checked((int)ReadLong(bytes, ref offset));
            offset += length + SyncLength;
            blocks++;
        }

        await Assert.That(blocks).IsEqualTo(BlockCount);
        await Assert.That(records).IsEqualTo((long)RowCount);
        await Assert.That(offset).IsEqualTo(bytes.Length);
    }

    /// <summary>Decodes an Avro zigzag integer.</summary>
    /// <param name="bytes">Container bytes.</param>
    /// <param name="offset">Current offset.</param>
    /// <returns>Decoded integer.</returns>
    private static long ReadLong(byte[] bytes, ref int offset)
    {
        ulong value = 0;
        var shift = 0;
        byte next;
        do
        {
            next = bytes[offset];
            offset++;
            value |= (ulong)(next & PayloadMask) << shift;
            shift += PayloadBits;
        }
        while ((next & Continuation) != 0);
        return (long)(value >> 1) ^ -((long)value & 1);
    }

    /// <summary>Supplies records with a null field.</summary>
    /// <returns>Input records.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows()
    {
        await Task.CompletedTask;
        for (var index = 0; index < RowCount; index++)
        {
            yield return new Dictionary<string, object?> { ["value"] = null };
        }
    }
}
