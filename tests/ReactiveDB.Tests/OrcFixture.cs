// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Builds small ORC containers independently of the reader.</summary>
internal static class OrcFixture
{
    /// <summary>Second protobuf field.</summary>
    private const int Second = 2;

    /// <summary>Third protobuf field.</summary>
    private const int Third = 3;

    /// <summary>Fourth protobuf field.</summary>
    private const int Fourth = 4;

    /// <summary>Fifth protobuf field.</summary>
    private const int Fifth = 5;

    /// <summary>Sixth protobuf field.</summary>
    private const int Sixth = 6;

    /// <summary>Seventh protobuf field.</summary>
    private const int Seventh = 7;

    /// <summary>Struct Kind.</summary>
    private const int StructKind = 12;

    /// <summary>Compression Block.</summary>
    private const int CompressionBlock = 262_144;

    /// <summary>Magic Field.</summary>
    private const int MagicField = 8000;

    /// <summary>Creates a file containing one value column named v.</summary>
    /// <param name="kind">ORC type kind.</param>
    /// <param name="count">Row count.</param>
    /// <param name="data">Data stream.</param>
    /// <param name="encoding">Column encoding.</param>
    /// <param name="present">Optional presence stream.</param>
    /// <param name="lengths">Optional length stream.</param>
    /// <param name="codec">ORC compression kind.</param>
    /// <returns>A readable file positioned at its start.</returns>
    internal static MemoryStream Single(int kind, int count, byte[] data, int encoding = 0, byte[]? present = null, byte[]? lengths = null, int codec = 0)
    {
        var streams = new List<(int Column, int Kind, byte[] Bytes)>();
        if (present is not null)
        {
            streams.Add((1, 0, present));
        }

        streams.Add((1, 1, data));
        if (lengths is not null)
        {
            streams.Add((1, Second, lengths));
        }

        return Create(count, [(StructKind, [1], ["v"]), (kind, [], [])], streams.ToArray(), [(0, 0), (encoding, 0)], codec: codec);
    }

    /// <summary>Creates a one-row dictionary encoded field.</summary>
    /// <param name="kind">ORC type.</param>
    /// <param name="encoding">Encoding code.</param>
    /// <param name="data">Dictionary indexes.</param>
    /// <param name="lengths">Entry lengths.</param>
    /// <param name="dictionary">Encoded dictionary data.</param>
    /// <param name="codec">ORC compression kind.</param>
    /// <returns>Reader fixture.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static MemoryStream DictionaryColumn(int kind, int encoding, byte[] data, byte[] lengths, byte[] dictionary, int codec = 0) =>
        Create(1, [(StructKind, [1], ["v"]), (kind, [], [])], [(1, 1, data), (1, Second, lengths), (1, Third, dictionary)], [(0, 0), (encoding, 1)], codec: codec);

    /// <summary>Creates a container preserving supplied stream order and duplicates.</summary>
    /// <param name="count">Row count.</param>
    /// <param name="types">Type descriptions including the root.</param>
    /// <param name="streams">Ordered streams.</param>
    /// <param name="encodings">Ordered column encodings.</param>
    /// <param name="indexLength">Length of the index region.</param>
    /// <param name="zone">Optional writer time zone.</param>
    /// <param name="codec">ORC compression kind.</param>
    /// <returns>A readable file positioned at its start.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static MemoryStream Create(
        int count,
        (int Kind, int[] Children, string[] Names)[] types,
        (int Column, int Kind, byte[] Bytes)[] streams,
        (int Encoding, int DictionarySize)[] encodings,
        int indexLength = 0,
        string? zone = null,
        int codec = 0) => CreateEncoded(count, Array.ConvertAll(types, static type => EncodeType(type.Kind, type.Children, type.Names)), streams, encodings, indexLength, zone, codec);

    /// <summary>Encodes one type description.</summary>
    /// <param name="kind">ORC type.</param>
    /// <param name="children">Child type indexes.</param>
    /// <param name="names">Child names.</param>
    /// <param name="identifier">Iceberg field identifier, or an empty string for none.</param>
    /// <returns>The encoded description.</returns>
    internal static byte[] EncodeType(int kind, int[] children, string[] names, string identifier = "")
    {
        using var description = new MemoryStream();
        Integer(description, 1, kind);
        foreach (var child in children)
        {
            Integer(description, Second, child);
        }

        foreach (var name in names)
        {
            Blob(description, Third, Encoding.UTF8.GetBytes(name));
        }

        if (identifier.Length != 0)
        {
            using var attribute = new MemoryStream();
            Blob(attribute, 1, "iceberg.id"u8.ToArray());
            Blob(attribute, Second, Encoding.UTF8.GetBytes(identifier));
            Blob(description, Seventh, attribute.ToArray());
        }

        return description.ToArray();
    }

    /// <summary>Creates a container from encoded type descriptions.</summary>
    /// <param name="count">Row count.</param>
    /// <param name="types">Encoded type descriptions including the root.</param>
    /// <param name="streams">Ordered streams.</param>
    /// <param name="encodings">Ordered column encodings.</param>
    /// <param name="indexLength">Length of the index region.</param>
    /// <param name="zone">Optional writer time zone.</param>
    /// <param name="codec">ORC compression kind.</param>
    /// <returns>A readable file positioned at its start.</returns>
    internal static MemoryStream CreateEncoded(
        int count,
        byte[][] types,
        (int Column, int Kind, byte[] Bytes)[] streams,
        (int Encoding, int DictionarySize)[] encodings,
        int indexLength = 0,
        string? zone = null,
        int codec = 0)
    {
        using var stripeFooter = new MemoryStream();
        using var body = new MemoryStream();
        foreach (var stream in streams)
        {
            var bytes = Compress(stream.Bytes, codec);
            using var description = new MemoryStream();
            Integer(description, 1, stream.Kind);
            Integer(description, Second, stream.Column);
            Integer(description, Third, bytes.Length);
            Blob(stripeFooter, 1, description.ToArray());
            body.Write(bytes);
        }

        foreach (var encoding in encodings)
        {
            using var description = new MemoryStream();
            Integer(description, 1, encoding.Encoding);
            Integer(description, Second, encoding.DictionarySize);
            Blob(stripeFooter, Second, description.ToArray());
        }

        if (zone is not null)
        {
            Blob(stripeFooter, Third, Encoding.UTF8.GetBytes(zone));
        }

        var tail = Compress(stripeFooter.ToArray(), codec);
        using var footer = new MemoryStream();
        using var stripe = new MemoryStream();
        Integer(stripe, 1, "ORC"u8.Length);
        Integer(stripe, Second, indexLength);
        Integer(stripe, Third, body.Length - indexLength);
        Integer(stripe, Fourth, tail.Length);
        Integer(stripe, Fifth, count);
        Blob(footer, Third, stripe.ToArray());
        foreach (var type in types)
        {
            Blob(footer, Fourth, type);
        }

        Integer(footer, Sixth, count);
        var footerBytes = Compress(footer.ToArray(), codec);
        return Container(body, tail, footerBytes, codec);
    }

    /// <summary>Frames a complete ORC file and postscript.</summary>
    /// <param name="body">Column streams.</param>
    /// <param name="tail">Stripe footer.</param>
    /// <param name="footerBytes">File footer.</param>
    /// <param name="codec">ORC compression kind.</param>
    /// <returns>A readable container.</returns>
    private static MemoryStream Container(MemoryStream body, byte[] tail, byte[] footerBytes, int codec)
    {
        using var post = new MemoryStream();
        Integer(post, 1, footerBytes.Length);
        Integer(post, Second, codec);
        Integer(post, Third, CompressionBlock);
        Integer(post, Fourth, 0);
        Integer(post, Fourth, StructKind);
        Blob(post, MagicField, "ORC"u8.ToArray());
        var result = new MemoryStream();
        result.Write("ORC"u8);
        body.Position = 0;
        body.CopyTo(result);
        result.Write(tail);
        result.Write(footerBytes);
        result.Write(post.ToArray());
        result.WriteByte(checked((byte)post.Length));
        result.Position = 0;
        return result;
    }

    /// <summary>Encodes an integer field.</summary>
    /// <param name="output">Destination.</param>
    /// <param name="field">Field number.</param>
    /// <param name="value">Field value.</param>
    private static void Integer(Stream output, int field, long value)
    {
        Varint(output, (ulong)(field << Third));
        Varint(output, unchecked((ulong)value));
    }

    /// <summary>Encodes a byte field.</summary>
    /// <param name="output">Destination.</param>
    /// <param name="field">Field number.</param>
    /// <param name="value">Field value.</param>
    private static void Blob(Stream output, int field, byte[] value)
    {
        Varint(output, (ulong)((field << Third) | Second));
        Varint(output, (ulong)value.Length);
        output.Write(value);
    }

    /// <summary>Encodes an unsigned protobuf varint.</summary>
    /// <param name="output">Destination.</param>
    /// <param name="value">Value.</param>
    private static void Varint(Stream output, ulong value)
    {
        const int shift = 7;
        const byte continuation = 128;
        while (value >= continuation)
        {
            output.WriteByte((byte)((value & (continuation - 1)) | continuation));
            value >>= shift;
        }

        output.WriteByte((byte)value);
    }

    /// <summary>Wraps compressed bytes in an ORC compression block.</summary>
    /// <param name="bytes">Uncompressed bytes.</param>
    /// <param name="codec">ORC compression kind.</param>
    /// <returns>Encoded bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Unknown codec.</exception>
    private static byte[] Compress(byte[] bytes, int codec)
    {
        if (codec == 0 || bytes.Length == 0)
        {
            return bytes;
        }

        byte[] payload;
        if (codec == 1)
        {
            using var compressed = new MemoryStream();
            using (var deflate = new DeflateStream(compressed, CompressionLevel.SmallestSize, true))
            {
                deflate.Write(bytes);
            }

            payload = compressed.ToArray();
        }
        else if (codec == Second)
        {
            payload = ParquetSnappyEncoder.Compress(bytes);
        }
        else if (codec == Third)
        {
            payload = [.. OrcLzoFixture.Literals(bytes), 0x11, 0, 0];
        }
        else if (codec == Fourth)
        {
            payload = ParquetLz4.Compress(bytes);
        }
        else if (codec == Fifth)
        {
            using var compressor = new ZstdSharp.Compressor();
            payload = compressor.Wrap(bytes).ToArray();
        }
        else
        {
            throw new ArgumentOutOfRangeException(nameof(codec));
        }

        var header = payload.Length << 1;
        using var result = new MemoryStream();
        const int headerBytes = 3;
        const int byteBits = 8;
        for (var index = 0; index < headerBytes; index++)
        {
            result.WriteByte((byte)(header >> (index * byteBits)));
        }

        result.Write(payload);
        return result.ToArray();
    }
}
