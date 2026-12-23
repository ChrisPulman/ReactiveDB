// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares LZO repeated-name metadata decoding with original ORC block framing.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("ORC LZO name bytes={NameBytes}")]
public class OrcLzoBenchmarks
{
    /// <summary>Maximum decoded compression block size.</summary>
    private const int BlockSize = 65_536;

    /// <summary>Prebuilt compressed metadata container.</summary>
    private byte[] _compressed = [];

    /// <summary>Equivalent metadata container using original blocks.</summary>
    private byte[] _original = [];

    /// <summary>Gets or sets the repeated ASCII field-name length.</summary>
    [Params(1024, 32_768)]
    public int NameBytes { get; set; }

    /// <summary>Writes an unsigned protobuf integer.</summary>
    /// <param name="stream">Destination.</param>
    /// <param name="value">Integer value.</param>
    public static void Varint(Stream stream, ulong value)
    {
        const int continuation = 128;
        const int shift = 7;
        while (value >= continuation)
        {
            stream.WriteByte((byte)((value & (continuation - 1)) | continuation));
            value >>= shift;
        }

        stream.WriteByte((byte)value);
    }

    /// <summary>Builds matching original or compressed blocks around an independently encoded footer.</summary>
    /// <param name="length">ASCII field-name length.</param>
    /// <param name="compressed">Whether to encode the name with an extended op32 match.</param>
    /// <returns>Complete ORC container.</returns>
    public static byte[] Fixture(int length, bool compressed)
    {
        using var root = new MemoryStream();
        root.Write([0x08, 0x0c, 0x10, 0x01, 0x1a]);
        Varint(root, (ulong)length);
        var rootPrefix = root.ToArray();
        using var prefix = new MemoryStream();
        prefix.WriteByte(0x22);
        Varint(prefix, (ulong)(rootPrefix.Length + length));
        prefix.Write(rootPrefix);
        var name = new byte[length];
        Array.Fill(name, (byte)'a');
        using var match = new MemoryStream();
        match.Write([0x12, (byte)'a', 0x20]);
        const int matchOverhead = 34;
        const int extension = 255;
        var remaining = length - matchOverhead;
        while (remaining > extension)
        {
            match.WriteByte(0);
            remaining -= extension;
        }

        match.WriteByte((byte)remaining);
        match.Write([0, 0, 0x11, 0, 0]);
        using var footer = new MemoryStream();
        Block(footer, prefix.ToArray(), true);
        Block(footer, compressed ? match.ToArray() : name, !compressed);
        Block(footer, [0x22, 0x02, 0x08, 0x07], true);
        using var post = new MemoryStream();
        post.WriteByte(0x08);
        Varint(post, (ulong)footer.Length);
        post.Write([0x10, 0x03, 0x18]);
        Varint(post, BlockSize);
        post.Write([0x22, 0x02, 0x00, 0x0c, 0x82, 0xf4, 0x03, 0x03, (byte)'O', (byte)'R', (byte)'C']);
        return [.. "ORC"u8, .. footer.ToArray(), .. post.ToArray(), checked((byte)post.Length)];
    }

    /// <summary>Writes a three-byte ORC compression frame and its payload.</summary>
    /// <param name="stream">Destination.</param>
    /// <param name="bytes">Encoded block.</param>
    /// <param name="original">Whether the payload is uncompressed.</param>
    public static void Block(Stream stream, byte[] bytes, bool original)
    {
        const int shift = 8;
        var header = (bytes.Length << 1) | (original ? 1 : 0);
        stream.WriteByte((byte)header);
        stream.WriteByte((byte)(header >> shift));
        const int highShift = 16;
        stream.WriteByte((byte)(header >> highShift));
        stream.Write(bytes);
    }

    /// <summary>Builds both fixtures and verifies the decoded field name before timing.</summary>
    /// <exception cref="InvalidOperationException">Metadata changes the repeated field name.</exception>
    [GlobalSetup]
    public void Setup()
    {
        _compressed = Fixture(NameBytes, true);
        _original = Fixture(NameBytes, false);
        var expected = new string('a', NameBytes);
        if (Lzo().Types[0].FieldNames[0] != expected || Original().Types[0].FieldNames[0] != expected)
        {
            throw new InvalidOperationException("Unexpected LZO metadata field name.");
        }
    }

    /// <summary>Parses metadata whose field name uses original block framing.</summary>
    /// <returns>Decoded metadata.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public OrcMetadata Original() => OrcFile.ReadMetadata(_original);

    /// <summary>Parses equivalent metadata whose field name uses an overlapping LZO match.</summary>
    /// <returns>Decoded metadata.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public OrcMetadata Lzo() => OrcFile.ReadMetadata(_compressed);
}
