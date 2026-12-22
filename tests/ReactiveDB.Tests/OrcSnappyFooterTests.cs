// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks raw Snappy blocks inside ORC metadata footers.</summary>
public sealed class OrcSnappyFooterTests
{
    /// <summary>Third fixture constant.</summary>
    private const int Third = 3;

    /// <summary>Second fixture constant.</summary>
    private const int Second = 2;

    /// <summary>Small block size fixture constant.</summary>
    private const int SmallBlockSize = 256;

    /// <summary>Large block size fixture constant.</summary>
    private const int LargeBlockSize = 131_072;

    /// <summary>Byte bits fixture constant.</summary>
    private const int ByteBits = 8;

    /// <summary>Continuation fixture constant.</summary>
    private const int Continuation = 128;

    /// <summary>Varint mask fixture constant.</summary>
    private const int VarintMask = 127;

    /// <summary>Extended length bias fixture constant.</summary>
    private const int ExtendedLengthBias = 59;

    /// <summary>Footer size fixture constant.</summary>
    private const int FooterSize = 22;

    /// <summary>Each copy form must reproduce an overlapping field name.</summary>
    /// <param name="tag">The copy tag and offset bytes.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("0902")]
    [Arguments("160200")]
    [Arguments("1702000000")]
    public async Task ReadsOverlappingCopy(string tag)
    {
        // Root struct with one integer field named abababab. The copy reads
        // from output it is also writing, so a non-overlapping copy is incorrect.
        byte[] prefix = [0x22, 0x0e, 0x08, 0x0c, 0x10, 0x01, 0x1a, 0x08, 0x61, 0x62];
        byte[] suffix = [0x22, 0x02, 0x08, 0x03, 0x30, 0x00];
        await using var block = new MemoryStream();
        Varint(block, FooterSize);
        Literal(block, prefix);
        block.Write(Convert.FromHexString(tag));
        Literal(block, suffix);

        var metadata = OrcFile.ReadMetadata(Container(block.ToArray(), SmallBlockSize));
        await Assert.That(metadata.RowCount).IsEqualTo(0UL);
        await Assert.That(metadata.Types.Count).IsEqualTo(Second);
        await Assert.That(metadata.Types[0].FieldNames[0]).IsEqualTo("abababab");
        await Assert.That(metadata.Types[1].Kind).IsEqualTo(Third);
    }

    /// <summary>Reads a copy whose offset requires more than two bytes.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ReadsFourByteCopyOffset()
    {
        const int distance = 65_536;
        const int copyLength = 8;
        await using var prefix = new MemoryStream();
        WriteSchemaPrefix(prefix, distance + copyLength);
        prefix.Write(Encoding.ASCII.GetBytes(new string('x', distance)));
        byte[] suffix = [0x22, 0x02, 0x08, 0x03, 0x30, 0x00];
        await using var block = new MemoryStream();
        Varint(block, (ulong)(prefix.Length + copyLength + suffix.Length));
        Literal(block, prefix.ToArray());
        block.Write([0x1f, 0x00, 0x00, 0x01, 0x00]);
        Literal(block, suffix);

        var metadata = OrcFile.ReadMetadata(Container(block.ToArray(), LargeBlockSize));
        await Assert.That(metadata.Types[0].FieldNames[0]).IsEqualTo(new('x', distance + copyLength));
        await Assert.That(metadata.Types[1].Kind).IsEqualTo(Third);
    }

    /// <summary>Reads literal lengths encoded in one, two and three extra bytes.</summary>
    /// <param name="nameLength">Length of the field name.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(60)]
    [Arguments(256)]
    [Arguments(65_536)]
    public async Task ReadsExtendedLiteralLengths(int nameLength)
    {
        var name = new string('z', nameLength);
        await using var footer = new MemoryStream();
        WriteSchemaPrefix(footer, nameLength);
        footer.Write(Encoding.ASCII.GetBytes(name));
        footer.Write([0x22, 0x02, 0x08, 0x03, 0x30, 0x00]);
        await using var block = new MemoryStream();
        Varint(block, (ulong)footer.Length);
        Literal(block, footer.ToArray());

        var metadata = OrcFile.ReadMetadata(Container(block.ToArray(), LargeBlockSize));
        await Assert.That(metadata.Types[0].FieldNames[0]).IsEqualTo(name);
        await Assert.That(metadata.Types[1].Kind).IsEqualTo(Third);
    }

    /// <summary>Writes the root schema up to the name payload.</summary>
    /// <param name="output">Fixture stream.</param>
    /// <param name="nameLength">Field length.</param>
    private static void WriteSchemaPrefix(Stream output, int nameLength)
    {
        using var type = new MemoryStream();
        type.Write([0x08, 0x0c, 0x10, 0x01, 0x1a]);
        Varint(type, (ulong)nameLength);
        output.WriteByte(0x22);
        Varint(output, (ulong)(type.Length + nameLength));
        type.Position = 0;
        type.CopyTo(output);
    }

    /// <summary>Writes a literal sequence.</summary>
    /// <param name="output">Fixture stream.</param>
    /// <param name="bytes">Literal bytes.</param>
    private static void Literal(Stream output, byte[] bytes)
    {
        var lengthMinusOne = bytes.Length - 1;
        if (bytes.Length <= 60)
        {
            output.WriteByte((byte)(lengthMinusOne << 2));
        }
        else
        {
            var lengthBytes = lengthMinusOne switch { <= byte.MaxValue => 1, <= ushort.MaxValue => Second, _ => Third };
            output.WriteByte((byte)((ExtendedLengthBias + lengthBytes) << 2));
            for (var i = 0; i < lengthBytes; i++)
            {
                output.WriteByte((byte)(lengthMinusOne >> (ByteBits * i)));
            }
        }

        output.Write(bytes);
    }

    /// <summary>Wraps one metadata block.</summary>
    /// <param name="block">Encoded payload.</param>
    /// <param name="blockSize">Maximum expanded length.</param>
    /// <returns>Complete file.</returns>
    private static byte[] Container(byte[] block, int blockSize)
    {
        using var output = new MemoryStream();
        output.Write("ORC"u8);
        var header = block.Length << 1;
        output.WriteByte((byte)header);
        output.WriteByte((byte)(header >> 8));
        output.WriteByte((byte)(header >> 16));
        output.Write(block);
        using var post = new MemoryStream();
        post.WriteByte(0x08);
        Varint(post, (ulong)(block.Length + Third));
        post.Write([0x10, 0x02, 0x18]);
        Varint(post, (ulong)blockSize);
        output.Write(post.ToArray());
        output.WriteByte((byte)post.Length);
        return output.ToArray();
    }

    /// <summary>Writes a variable-length integer.</summary>
    /// <param name="output">Fixture stream.</param>
    /// <param name="value">Integer to write.</param>
    private static void Varint(Stream output, ulong value)
    {
        while (value >= Continuation)
        {
            output.WriteByte((byte)((value & VarintMask) | Continuation));
            value >>= 7;
        }

        output.WriteByte((byte)value);
    }
}
