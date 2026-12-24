// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures repeated public metadata reads with compressed ORC footers.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("ORC compressed metadata")]
public class OrcCompressionBenchmarks
{
    /// <summary>String kind fixture constant.</summary>
    private const int StringKind = 7;

    /// <summary>Fifth fixture constant.</summary>
    private const int Fifth = 5;

    /// <summary>Fourth fixture constant.</summary>
    private const int Fourth = 4;

    /// <summary>Second fixture constant.</summary>
    private const int Second = 2;

    /// <summary>Struct kind fixture constant.</summary>
    private const int StructKind = 12;

    /// <summary>Sixth fixture constant.</summary>
    private const int Sixth = 6;

    /// <summary>Third fixture constant.</summary>
    private const int Third = 3;

    /// <summary>Magic field fixture constant.</summary>
    private const int MagicField = 8000;

    /// <summary>Reads per invocation, also used to normalize reported costs.</summary>
    private const int Reads = 16;

    /// <summary>Compression chunk size, allowing the larger footer to span chunks.</summary>
    private const int BlockSize = 16_384;

    /// <summary>Number of application histogram metadata entries.</summary>
    private const int Entries = 8;

    /// <summary>Complete fixture reused by every measured read.</summary>
    private byte[] _file = [];

    /// <summary>Gets or sets the ORC compression codec.</summary>
    [Params("Zlib", "Snappy", "Lz4", "Zstd")]
    public string Codec { get; set; } = "Zlib";

    /// <summary>Gets or sets the total bytes of binary histogram counters.</summary>
    [Params(4096, 65_536)]
    public int MetadataBytes { get; set; }

    /// <summary>Builds compressed fixtures and validates their decoded schema.</summary>
    /// <exception cref="InvalidOperationException">A fixture fails validation.</exception>
    [GlobalSetup]
    public void Setup()
    {
        var footer = CreateFooter();
        using var framed = new MemoryStream();
        for (var offset = 0; offset < footer.Length; offset += BlockSize)
        {
            var block = footer.AsSpan(offset, Math.Min(BlockSize, footer.Length - offset)).ToArray();
            var compressed = Compress(block);
            if (compressed.Length >= block.Length)
            {
                throw new InvalidOperationException("ORC metadata fixture must exercise compressed blocks.");
            }

            var header = compressed.Length << 1;
            framed.WriteByte((byte)header);
            framed.WriteByte((byte)(header >> 8));
            framed.WriteByte((byte)(header >> 16));
            framed.Write(compressed);
        }

        using var post = new MemoryStream();
        Integer(post, 1, (ulong)framed.Length);
        Integer(post, Second, Codec switch { "Zlib" => 1, "Snappy" => Second, "Lz4" => Fourth, "Zstd" => Fifth, _ => throw new InvalidOperationException("Unknown benchmark codec.") });
        Integer(post, Third, BlockSize);
        Integer(post, Fourth, 0);
        Integer(post, Fourth, StructKind);
        Blob(post, MagicField, "ORC"u8);
        _file = [.. "ORC"u8, .. framed.ToArray(), .. post.ToArray(), checked((byte)post.Length)];

        Validate();
    }

    /// <summary>Parses the same compressed file repeatedly without fixture construction.</summary>
    /// <returns>The final parsed metadata, keeping the result observable.</returns>
    [Benchmark(OperationsPerInvoke = Reads)]
    public OrcMetadata ReadMetadata()
    {
        var metadata = OrcFile.ReadMetadata(_file);
        for (var read = 1; read < Reads; read++)
        {
            metadata = OrcFile.ReadMetadata(_file);
        }

        return metadata;
    }

    /// <summary>Writes a protobuf integer field.</summary>
    /// <param name="output">Destination.</param>
    /// <param name="field">Field number.</param>
    /// <param name="value">Integer value.</param>
    private static void Integer(Stream output, int field, ulong value)
    {
        Varint(output, (ulong)(field << 3));
        Varint(output, value);
    }

    /// <summary>Writes a protobuf byte field.</summary>
    /// <param name="output">Destination.</param>
    /// <param name="field">Field number.</param>
    /// <param name="value">Field payload.</param>
    private static void Blob(Stream output, int field, ReadOnlySpan<byte> value)
    {
        Varint(output, (ulong)((field << 3) | Second));
        Varint(output, (ulong)value.Length);
        output.Write(value);
    }

    /// <summary>Writes an unsigned protobuf integer.</summary>
    /// <param name="output">Destination.</param>
    /// <param name="value">Integer value.</param>
    private static void Varint(Stream output, ulong value)
    {
        const int continuation = 128;
        while (value >= continuation)
        {
            output.WriteByte((byte)((value & (continuation - 1)) | continuation));
            value >>= 7;
        }

        output.WriteByte((byte)value);
    }

    /// <summary>Checks the decoded metadata before timing the reader.</summary>
    /// <exception cref="InvalidOperationException">Unexpected schema.</exception>
    private void Validate()
    {
        var metadata = ReadMetadata();
        VerifyHistograms(metadata.UserMetadata);
        if (metadata.RowCount != 0 || metadata.Stripes.Count != 0 || metadata.Types.Count != Second
            || metadata.Types[0].Kind != StructKind || metadata.Types[0].Children.Count != 1
            || metadata.Types[0].Children[0] != 1 || metadata.Types[0].FieldNames.Count != 1
            || metadata.Types[0].FieldNames[0] != "value" || metadata.Types[1].Kind != StringKind)
        {
            throw new InvalidOperationException("ORC compressed metadata fixture decoded an unexpected schema.");
        }
    }

    /// <summary>Checks every histogram before collecting timing samples.</summary>
    /// <param name="histograms">Decoded user metadata.</param>
    /// <exception cref="InvalidOperationException">Unexpected counter payload.</exception>
    private void VerifyHistograms(IReadOnlyDictionary<string, ReadOnlyMemory<byte>> histograms)
    {
        for (var index = 0; index < Entries; index++)
        {
            var bytes = histograms[$"application.histogram.{index}"];
            if (bytes.Length != MetadataBytes / Entries || BinaryPrimitives.ReadInt32LittleEndian(bytes.Span) != index + 1)
            {
                throw new InvalidOperationException("ORC histogram bytes did not round trip.");
            }
        }
    }

    /// <summary>Creates an empty string-column file with application histogram metadata.</summary>
    /// <returns>Uncompressed protobuf footer.</returns>
    private byte[] CreateFooter()
    {
        using var footer = new MemoryStream();
        using var root = new MemoryStream();
        Integer(root, 1, StructKind);
        Integer(root, Second, 1);
        Blob(root, Third, "value"u8);
        Blob(footer, Fourth, root.ToArray());
        Blob(footer, Fourth, [0x08, 0x07]);
        for (var entry = 0; entry < Entries; entry++)
        {
            // Sparse binary counters are common in application metadata and exercise
            // actual copy/match decoding rather than literal-only codec fixtures.
            var counters = new byte[MetadataBytes / Entries];
            BinaryPrimitives.WriteInt32LittleEndian(counters, entry + 1);
            using var user = new MemoryStream();
            Blob(user, 1, Encoding.UTF8.GetBytes($"application.histogram.{entry}"));
            Blob(user, Second, counters);
            Blob(footer, Fifth, user.ToArray());
        }

        Integer(footer, Sixth, 0);
        return footer.ToArray();
    }

    /// <summary>Compresses outside the measured operation using existing codec encoders.</summary>
    /// <param name="block">Raw compression chunk.</param>
    /// <returns>Encoded codec bytes without ORC framing.</returns>
    private byte[] Compress(byte[] block)
    {
        if (Codec == "Snappy")
        {
            return ParquetSnappyEncoder.Compress(block);
        }

        if (Codec == "Lz4")
        {
            return ParquetLz4.Compress(block);
        }

        if (Codec == "Zstd")
        {
            using var compressor = new ZstdSharp.Compressor();
            return compressor.Wrap(block).ToArray();
        }

        using var output = new MemoryStream();
        using (var compressor = new DeflateStream(output, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            compressor.Write(block);
        }

        return output.ToArray();
    }
}
