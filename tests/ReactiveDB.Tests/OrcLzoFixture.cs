// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Builds ORC files around raw LZO blocks for compression tests.</summary>
internal static partial class OrcLzoFixture
{
    /// <summary>Places a compressed field name between original footer blocks.</summary>
    /// <param name="block">Raw LZO block for the field name.</param>
    /// <param name="decodedLength">Expected field name length in bytes.</param>
    /// <param name="blockSize">Maximum decoded size of each block.</param>
    /// <returns>Complete ORC file bytes.</returns>
    internal static byte[] File(byte[] block, int decodedLength, int blockSize = 65_536)
    {
        using var typePrefix = new MemoryStream();
        typePrefix.Write([0x08, 0x0c, 0x10, 0x01, 0x1a]);
        WriteFixtureVarint(typePrefix, decodedLength);

        using var prefix = new MemoryStream();
        prefix.WriteByte(0x22);
        WriteFixtureVarint(prefix, checked((int)typePrefix.Length + decodedLength));
        typePrefix.Position = 0;
        typePrefix.CopyTo(prefix);

        using var footer = new MemoryStream();
        AppendFixtureBlock(footer, prefix.ToArray(), original: true);
        AppendFixtureBlock(footer, block, original: false);
        AppendFixtureBlock(footer, [0x22, 0x02, 0x08, 0x03, 0x30, 0x00], original: true);

        using var postscript = new MemoryStream();
        postscript.WriteByte(0x08);
        WriteFixtureVarint(postscript, checked((int)footer.Length));
        postscript.Write([0x10, 0x03, 0x18]);
        WriteFixtureVarint(postscript, blockSize);

        using var file = new MemoryStream();
        file.Write("ORC"u8);
        footer.Position = 0;
        footer.CopyTo(file);
        postscript.Position = 0;
        postscript.CopyTo(file);
        file.WriteByte(checked((byte)postscript.Length));
        return file.ToArray();
    }

    /// <summary>Writes an ORC block with its three-byte header.</summary>
    /// <param name="stream">Destination.</param>
    /// <param name="block">Encoded block.</param>
    /// <param name="original">Whether the block is uncompressed.</param>
    private static void AppendFixtureBlock(Stream stream, byte[] block, bool original)
    {
        const int byteBits = 8;
        var header = (block.Length << 1) | (original ? 1 : 0);
        stream.WriteByte((byte)header);
        stream.WriteByte((byte)(header >> byteBits));
        const int highShift = 16;
        stream.WriteByte((byte)(header >> highShift));
        stream.Write(block);
    }

    /// <summary>Writes a non-negative protobuf integer.</summary>
    /// <param name="stream">Destination.</param>
    /// <param name="value">Value to encode.</param>
    private static void WriteFixtureVarint(Stream stream, int value)
    {
        const int continuation = 128;
        const int mask = 127;
        const int bits = 7;
        while (value >= continuation)
        {
            stream.WriteByte((byte)((value & mask) | continuation));
            value >>= bits;
        }

        stream.WriteByte((byte)value);
    }
}
