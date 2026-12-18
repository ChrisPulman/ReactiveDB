// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Footer-only column metadata tests.</summary>
public sealed class ParquetColumnMetadataTests
{
    /// <summary>Equal page offset mutation.</summary>
    private const int Wire17 = 17;

    /// <summary>Reversed page offset mutation.</summary>
    private const int Wire18 = 18;

    /// <summary>Dictionary fixture selector.</summary>
    private const int Wire16 = 16;

    /// <summary>Dictionary offset identifier.</summary>
    private const int Wire11 = 11;

    /// <summary>Mutation identifier.</summary>
    private const int Wire13 = 13;

    /// <summary>Mutation identifier.</summary>
    private const int Wire14 = 14;

    /// <summary>Fixture wire constant 2.</summary>
    private const int Wire2 = 2;

    /// <summary>Fixture wire constant 3.</summary>
    private const int Wire3 = 3;

    /// <summary>Fixture wire constant 4.</summary>
    private const int Wire4 = 4;

    /// <summary>Fixture wire constant 5.</summary>
    private const int Wire5 = 5;

    /// <summary>Fixture wire constant 6.</summary>
    private const int Wire6 = 6;

    /// <summary>Fixture wire constant 7.</summary>
    private const int Wire7 = 7;

    /// <summary>Fixture wire constant 8.</summary>
    private const int Wire8 = 8;

    /// <summary>Fixture wire constant 9.</summary>
    private const int Wire9 = 9;

    /// <summary>Fixture wire constant 10.</summary>
    private const int Wire10 = 10;

    /// <summary>Fixture wire constant 12.</summary>
    private const int Wire12 = 12;

    /// <summary>Fixture wire constant 15.</summary>
    private const int Wire15 = 15;

    /// <summary>Fixture wire constant 31.</summary>
    private const int Wire31 = 31;

    /// <summary>Fixture wire constant 4L.</summary>
    private const long Wire4L = 4L;

    /// <summary>Fixture wire constant 63.</summary>
    private const int Wire63 = 63;

    /// <summary>Fixture wire constant 128.</summary>
    private const int Wire128 = 128;

    /// <summary>Fixture wire constant 127.</summary>
    private const int Wire127 = 127;

    /// <summary>Empty encoding inventories and zero dictionary sentinels retain readable metadata.</summary>
    /// <param name="sentinel">Whether to write the dictionary sentinel.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task LegacyMetadata(bool sentinel)
    {
        const int emptyEncodings = 19;
        const int zeroDictionary = 20;
        await using var stream = Fixture(sentinel ? zeroDictionary : emptyEncodings);
        var columns = await Parquet.ReadColumnMetadataAsync(stream, default);
        await Assert.That(columns.Count).IsEqualTo(1);
        await Assert.That(columns[0].DictionaryPageOffset).IsNull();
        await Assert.That(columns[0].Encodings.Count).IsEqualTo(sentinel ? 1 : 0);
    }

    /// <summary>A dictionary-only zero-value chunk does not require a data page.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DictionaryOnlyMetadata()
    {
        const int dictionaryOnly = 21;
        await using var stream = Fixture(dictionaryOnly);
        var columns = await Parquet.ReadColumnMetadataAsync(stream, default);
        await Assert.That(columns[0].NumValues).IsEqualTo(0L);
        await Assert.That(columns[0].DataPageOffset).IsEqualTo(0L);
        await Assert.That(columns[0].DictionaryPageOffset).IsEqualTo(Wire4L);
    }

    /// <summary>Reads metadata even when page payload is invalid.</summary>
    /// <param name="mode">Dictionary fixture selector.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(16)]
    public async Task Metadata(int mode)
    {
        await using var stream = Fixture(mode);
        var columns = await Parquet.ReadColumnMetadataAsync(stream, default);
        await Assert.That(columns.Count).IsEqualTo(1);
        await Assert.That(columns[0].Path[0]).IsEqualTo("x");
        await Assert.That(columns[0].NumValues).IsEqualTo(1L);
        await Assert.That(columns[0].Codec).IsEqualTo(0L);
        await Assert.That(columns[0].DataPageOffset).IsEqualTo(mode == Wire16 ? Wire5 : Wire4L);
        await Assert.That(columns[0].RowGroupIndex).IsEqualTo(0);
        await Assert.That(columns[0].CompressedSize).IsEqualTo(mode == Wire16 ? Wire2 : 1L);
        await Assert.That(columns[0].UncompressedSize).IsEqualTo(1L);
        await Assert.That(columns[0].Encodings[0]).IsEqualTo(0L);
        await Assert.That(columns[0].DictionaryPageOffset).IsEqualTo(mode == Wire16 ? Wire4L : (long?)null);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Rejects malformed counts and bounds.</summary>
    /// <param name="mode">Fixture mutation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    [Arguments(5)]
    [Arguments(6)]
    [Arguments(7)]
    [Arguments(8)]
    [Arguments(9)]
    [Arguments(10)]
    [Arguments(11)]
    [Arguments(12)]
    [Arguments(13)]
    [Arguments(14)]
    [Arguments(15)]
    [Arguments(17)]
    [Arguments(18)]
    public async Task Invalid(int mode)
    {
        await using var stream = Fixture(mode);
        await Assert.ThrowsAsync<FormatException>(() => Parquet.ReadColumnMetadataAsync(stream, default));
    }

    /// <summary>Checks cancellation and null source validation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Arguments()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(static () => Parquet.ReadColumnMetadataAsync(null!, default));
        await using var stream = Fixture(0);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => Parquet.ReadColumnMetadataAsync(stream, cancellation.Token));
        await using var unseekable = new System.IO.Compression.GZipStream(stream, System.IO.Compression.CompressionMode.Decompress, leaveOpen: true);
        await Assert.ThrowsAsync<ArgumentException>(() => Parquet.ReadColumnMetadataAsync(unseekable, default));
        var closed = new MemoryStream();
        await closed.DisposeAsync();
        await Assert.ThrowsAsync<ArgumentException>(() => Parquet.ReadColumnMetadataAsync(closed, default));
    }

    /// <summary>Builds a compact footer with opaque page bytes.</summary>
    /// <param name="mode">Mutation selector.</param>
    /// <returns>The stream.</returns>
    private static MemoryStream Fixture(int mode)
    {
        var detail = new Dictionary<int, object>
        {
            [Wire2] = new List<object> { 0 },
            [Wire3] = new List<object> { "x"u8.ToArray() },
            [Wire4] = 0,
            [Wire5] = mode == 1 ? -1L : 1L,
            [Wire6] = mode == Wire2 ? -1L : 1L,
            [Wire7] = mode switch { Wire3 => -1L, Wire4 => long.MaxValue, _ => 1L },
            [Wire9] = mode == Wire5 ? 0L : Wire4L,
        };
        Mutate(detail, mode);
        var chunk = new Dictionary<int, object> { [Wire3] = detail };
        if (mode == Wire8)
        {
            chunk[1] = "external"u8.ToArray();
        }

        var metadata = Groups(chunk, mode);
        var stream = new MemoryStream();
        stream.Write("PAR1"u8);
        stream.Write(new byte[Wire4]);
        var start = stream.Position;
        Struct(stream, metadata);
        var length = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(length, (int)(stream.Position - start));
        stream.Write(length);
        stream.Write("PAR1"u8);
        return stream;
    }

    /// <summary>Mutates malformed chunk fields.</summary>
    /// <param name="detail">Metadata.</param>
    /// <param name="mode">Mutation.</param>
    private static void Mutate(Dictionary<int, object> detail, int mode)
    {
        MutateLegacy(detail, mode);
        switch (mode)
        {
            case Wire16:
                {
                    detail[Wire11] = Wire4L;
                    detail[Wire9] = (long)Wire5;
                    detail[Wire7] = (long)Wire2;
                    break;
                }

            case Wire17:
                {
                    detail[Wire11] = Wire4L;
                    break;
                }

            case Wire18:
                {
                    detail[Wire11] = (long)Wire5;
                    break;
                }

            case Wire6:
                {
                    detail[Wire3] = new List<object>();
                    break;
                }

            case Wire7:
                {
                    detail[Wire2] = new List<object> { "invalid" };
                    break;
                }

            case Wire10:
                {
                    detail[Wire3] = new List<object> { Array.Empty<byte>() };
                    break;
                }

            case Wire12:
                {
                    detail[Wire9] = long.MaxValue;
                    break;
                }

            case Wire15:
                {
                    detail[Wire7] = 0L;
                    break;
                }

            case Wire13:
                {
                    detail[Wire11] = long.MaxValue;
                    break;
                }
        }
    }

    /// <summary>Applies legacy writer metadata omissions.</summary>
    /// <param name="detail">Column metadata.</param>
    /// <param name="mode">Fixture selector.</param>
    private static void MutateLegacy(Dictionary<int, object> detail, int mode)
    {
        const int emptyEncodings = 19;
        const int zeroDictionary = 20;
        const int dictionaryOnly = 21;
        if (mode == emptyEncodings)
        {
            detail[Wire2] = new List<object>();
        }
        else if (mode == zeroDictionary)
        {
            detail[Wire11] = 0L;
        }
        else if (mode == dictionaryOnly)
        {
            detail[Wire5] = 0L;
            detail[Wire9] = 0L;
            detail[Wire11] = Wire4L;
        }
    }

    /// <summary>Creates group metadata.</summary>
    /// <param name="chunk">Column chunk.</param>
    /// <param name="mode">Mutation.</param>
    /// <returns>File metadata.</returns>
    private static Dictionary<int, object> Groups(Dictionary<int, object> chunk, int mode)
    {
        const int dictionaryOnly = 21;
        var rows = mode == dictionaryOnly ? 0L : 1L;
        var group = new Dictionary<int, object> { [1] = new List<object> { chunk }, [Wire3] = mode == Wire9 ? -1L : rows };
        var groups = new List<object>();
        if (mode == Wire14)
        {
            groups.Add(new Dictionary<int, object> { [1] = new List<object>(), [Wire3] = long.MaxValue });
        }

        groups.Add(group);
        return new Dictionary<int, object> { [Wire3] = mode == Wire11 ? 0L : rows, [Wire4] = groups };
    }

    /// <summary>Writes explicit compact field identifiers without delta headers.</summary>
    /// <param name="stream">The output buffer.</param>
    /// <param name="value">The structure fields.</param>
    private static void Struct(Stream stream, Dictionary<int, object> value)
    {
        foreach (var (key, item) in value)
        {
            stream.WriteByte(Type(item));
            Varint(stream, (ulong)key * Wire2);
            Value(stream, item);
        }

        stream.WriteByte(0);
    }

    /// <summary>Identifies the compact wire type of fixture values.</summary>
    /// <param name="value">A fixture value.</param>
    /// <returns>The compact wire type.</returns>
    private static byte Type(object value) => value switch
    {
        bool flag => flag ? (byte)1 : (byte)Wire2,
        int => Wire5,
        long => Wire6,
        byte[] => Wire8,
        List<object> => Wire9,
        _ => Wire12,
    };

    /// <summary>Writes a compact payload.</summary>
    /// <param name="stream">The output buffer.</param>
    /// <param name="value">The fixture value.</param>
    private static void Value(Stream stream, object value)
    {
        switch (value)
        {
            case bool:
                {
                    break;
                }

            case int number:
                {
                    Varint(stream, (ulong)((number << 1) ^ (number >> Wire31)));
                    break;
                }

            case long number:
                {
                    Varint(stream, (ulong)((number << 1) ^ (number >> Wire63)));
                    break;
                }

            case byte[] bytes:
                {
                    Varint(stream, (ulong)bytes.Length);
                    stream.Write(bytes);
                    break;
                }

            case List<object> list:
                {
                    stream.WriteByte((byte)((Math.Min(list.Count, Wire15) << Wire4) | (list.Count == 0 ? Wire12 : Type(list[0]))));
                    if (list.Count >= Wire15)
                    {
                        Varint(stream, (ulong)list.Count);
                    }

                    foreach (var item in list)
                    {
                        Value(stream, item);
                    }

                    break;
                }

            case Dictionary<int, object> fields:
                {
                    Struct(stream, fields);
                    break;
                }
        }
    }

    /// <summary>Writes an unsigned variable length integer.</summary>
    /// <param name="stream">The output buffer.</param>
    /// <param name="value">The integer.</param>
    private static void Varint(Stream stream, ulong value)
    {
        while (value >= Wire128)
        {
            stream.WriteByte((byte)((value & Wire127) | Wire128));
            value >>= Wire7;
        }

        stream.WriteByte((byte)value);
    }
}
