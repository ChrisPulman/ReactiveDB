// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Independently checks compressed ORC postscript and directory metadata.</summary>
public sealed class OrcCompressedDirectoryTests
{
    /// <summary>Requested ORC compression block size.</summary>
    private const int BlockSize = 1024;

    /// <summary>Number of nonempty fixture rows.</summary>
    private const int RowCount = 2;

    /// <summary>Non-null fixture value.</summary>
    private const int Value = 7;

    /// <summary>Header and compressed block header length.</summary>
    private const int HeaderLength = 3;

    /// <summary>Protobuf wire type bit mask.</summary>
    private const int WireMask = 7;

    /// <summary>Protobuf compression field number and length-delimited wire type.</summary>
    private const int Two = 2;

    /// <summary>Bits in one byte.</summary>
    private const int ByteBits = 8;

    /// <summary>Bits in two bytes.</summary>
    private const int TwoByteBits = 16;

    /// <summary>Protobuf variable integer payload bits.</summary>
    private const int VarintBits = 7;

    /// <summary>Protobuf variable integer payload mask.</summary>
    private const int PayloadMask = 127;

    /// <summary>Protobuf variable integer continuation bit.</summary>
    private const int Continuation = 128;

    /// <summary>Postscript version field number.</summary>
    private const int VersionField = 4;

    /// <summary>Postscript ORC magic field number.</summary>
    private const int MagicField = 8000;

    /// <summary>ORC minor version.</summary>
    private const int MinorVersion = 12;

    /// <summary>Fixture column name.</summary>
    private const string Column = "v";

    /// <summary>ORC header and postscript magic.</summary>
    private const string Magic = "ORC";

    /// <summary>Checks postscript codec, footer frames, metadata and rows for empty and populated files.</summary>
    /// <param name="codec">Compression codec.</param>
    /// <param name="empty">Whether no rows are written.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(OrcCompression.None, false)]
    [Arguments(OrcCompression.Zlib, false)]
    [Arguments(OrcCompression.Snappy, false)]
    [Arguments(OrcCompression.Lzo, false)]
    [Arguments(OrcCompression.Lz4, false)]
    [Arguments(OrcCompression.Zstandard, false)]
    [Arguments(OrcCompression.None, true)]
    [Arguments(OrcCompression.Zlib, true)]
    [Arguments(OrcCompression.Snappy, true)]
    [Arguments(OrcCompression.Lzo, true)]
    [Arguments(OrcCompression.Lz4, true)]
    [Arguments(OrcCompression.Zstandard, true)]
    public async Task PostscriptAndMetadata(OrcCompression codec, bool empty)
    {
        OrcColumn[] columns = [new(Column, OrcColumnKind.Int)];
        object?[][] input = empty ? [] : [[Value], [null]];
        var options = new OrcWriteOptions { Compression = codec, BlockSize = BlockSize, StripeRows = 1 };
        await using var stream = new MemoryStream();
        await OrcFile.WriteAsync(stream, columns, input.ToAsyncEnumerable(), options, CancellationToken.None);
        var file = stream.ToArray();
        await CheckPostscriptAsync(file, codec);
        var metadata = OrcFile.ReadMetadata(file);
        await Assert.That(metadata.RowCount).IsEqualTo((ulong)input.Length);
        await Assert.That(metadata.Stripes.Count).IsEqualTo(input.Length);
        await Assert.That(metadata.Types.Count).IsEqualTo(RowCount);
        await Assert.That(metadata.Types[0].FieldNames[0]).IsEqualTo(Column);
        await Assert.That(metadata.Types[1].Kind).IsEqualTo((int)OrcColumnKind.Int);
        stream.Position = 0;
        var rows = await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(input.Length);
        if (!empty)
        {
            await Assert.That(rows[0][Column]).IsEqualTo(Value);
            await Assert.That(rows[1][Column]).IsNull();
        }

        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Parses protobuf postscript fields without using the ORC metadata parser.</summary>
    /// <param name="file">Complete exported file.</param>
    /// <param name="codec">Expected compression.</param>
    /// <returns>Assertion completion.</returns>
    /// <exception cref="InvalidDataException">A postscript field is malformed.</exception>
    /// <exception cref="OverflowException">A postscript field is too large.</exception>
    private static async Task CheckPostscriptAsync(byte[] file, OrcCompression codec)
    {
        await Assert.That(Encoding.ASCII.GetString(file, 0, HeaderLength)).IsEqualTo(Magic);
        var end = file.Length - 1;
        var start = end - file[^1];
        var (fields, magic) = ParsePostscript(file, start, end);
        await Assert.That(magic).IsEqualTo(Magic);
        await Assert.That(fields[Two][0]).IsEqualTo((ulong)codec);
        await Assert.That(fields[VersionField].Count).IsEqualTo(RowCount);
        await Assert.That(fields[VersionField][0]).IsEqualTo(0UL);
        await Assert.That(fields[VersionField][1]).IsEqualTo((ulong)MinorVersion);
        var footerLength = checked((int)fields[1][0]);
        await Assert.That(footerLength > 0).IsTrue();
        var footerStart = start - footerLength;
        await Assert.That(footerStart >= HeaderLength).IsTrue();
        if (codec == OrcCompression.None)
        {
            return;
        }

        await Assert.That(fields[HeaderLength][0]).IsEqualTo((ulong)BlockSize);
        await CheckFramesAsync(file, footerStart, start);
    }

    /// <summary>Decodes postscript varint and length-delimited fields.</summary>
    /// <param name="file">Complete file bytes.</param>
    /// <param name="start">Postscript start.</param>
    /// <param name="end">Postscript end.</param>
    /// <returns>Numeric fields and magic text.</returns>
    /// <exception cref="InvalidDataException">A field has an invalid wire type or length.</exception>
    /// <exception cref="OverflowException">A field length is too large.</exception>
    private static (Dictionary<int, List<ulong>> Fields, string? Magic) ParsePostscript(byte[] file, int start, int end)
    {
        var position = start;
        var fields = new Dictionary<int, List<ulong>>();
        string? magic = null;
        while (position < end)
        {
            var tag = ReadVarint(file, ref position, end);
            var field = (int)(tag >> HeaderLength);
            var wire = (int)(tag & WireMask);
            if (wire == 0)
            {
                Add(fields, field, ReadVarint(file, ref position, end));
                continue;
            }

            if (wire != Two)
            {
                throw new InvalidDataException("Unexpected postscript wire type.");
            }

            magic = ReadDelimited(file, ref position, end, field, fields, magic);
        }

        return (fields, magic);
    }

    /// <summary>Decodes a packed version or skips another length-delimited field.</summary>
    /// <param name="file">Complete file bytes.</param>
    /// <param name="position">Current byte offset.</param>
    /// <param name="end">Postscript end.</param>
    /// <param name="field">Current field number.</param>
    /// <param name="fields">Accumulated numeric values.</param>
    /// <param name="magic">Previously observed magic.</param>
    /// <returns>Updated magic text.</returns>
    /// <exception cref="InvalidDataException">The field is truncated.</exception>
    /// <exception cref="OverflowException">The field length is too large.</exception>
    private static string? ReadDelimited(byte[] file, ref int position, int end, int field, Dictionary<int, List<ulong>> fields, string? magic)
    {
        var length = checked((int)ReadVarint(file, ref position, end));
        var itemEnd = checked(position + length);
        if (itemEnd > end)
        {
            throw new InvalidDataException("Truncated postscript field.");
        }

        if (field == VersionField)
        {
            while (position < itemEnd)
            {
                Add(fields, field, ReadVarint(file, ref position, itemEnd));
            }

            return magic;
        }

        if (field == MagicField)
        {
            magic = Encoding.ASCII.GetString(file, position, length);
        }

        position = itemEnd;
        return magic;
    }

    /// <summary>Checks that compressed footer blocks cover precisely the advertised footer bytes.</summary>
    /// <param name="file">Complete file.</param>
    /// <param name="start">Footer start offset.</param>
    /// <param name="end">Postscript start offset.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckFramesAsync(byte[] file, int start, int end)
    {
        var offset = start;
        while (offset < end)
        {
            await Assert.That(end - offset >= HeaderLength).IsTrue();
            var header = file[offset] | (file[offset + 1] << ByteBits) | (file[offset + Two] << TwoByteBits);
            var length = header >> 1;
            await Assert.That(length is > 0 and <= BlockSize).IsTrue();
            offset += HeaderLength + length;
            await Assert.That(offset <= end).IsTrue();
        }

        await Assert.That(offset).IsEqualTo(end);
    }

    /// <summary>Reads one bounded protobuf variable integer.</summary>
    /// <param name="bytes">Encoded buffer.</param>
    /// <param name="position">Current byte offset.</param>
    /// <param name="end">Exclusive field boundary.</param>
    /// <returns>Decoded unsigned integer.</returns>
    /// <exception cref="InvalidDataException">The variable integer is malformed.</exception>
    private static ulong ReadVarint(byte[] bytes, ref int position, int end)
    {
        var shift = 0;
        var value = 0UL;
        while (position < end && shift < sizeof(ulong) * ByteBits)
        {
            var next = bytes[position];
            position++;
            value |= (ulong)(next & PayloadMask) << shift;
            if ((next & Continuation) == 0)
            {
                return value;
            }

            shift += VarintBits;
        }

        throw new InvalidDataException("Invalid postscript varint.");
    }

    /// <summary>Appends a numeric postscript field.</summary>
    /// <param name="fields">Parsed values by field number.</param>
    /// <param name="field">Field number.</param>
    /// <param name="value">Decoded value.</param>
    private static void Add(Dictionary<int, List<ulong>> fields, int field, ulong value)
    {
        ref var values = ref CollectionsMarshal.GetValueRefOrAddDefault(fields, field, out _);
        values ??= [];
        values.Add(value);
    }
}
