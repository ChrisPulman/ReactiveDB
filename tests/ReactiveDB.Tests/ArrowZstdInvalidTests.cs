// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using static ReactiveDB.Tests.ArrowFlatBuilder;

namespace ReactiveDB.Tests;

/// <summary>Rejects malformed and unsupported compressed Arrow record batch buffers.</summary>
public sealed class ArrowZstdInvalidTests
{
    /// <summary>Zstandard compression codec discriminator.</summary>
    private const byte ZstandardCodec = 1;

    /// <summary>Supported per-buffer compression method.</summary>
    private const byte BufferMethod = 0;

    /// <summary>Record batch compression descriptor slot.</summary>
    private const int CompressionSlot = 3;

    /// <summary>Compression descriptor method slot.</summary>
    private const int MethodSlot = 1;

    /// <summary>Width of the decompressed-length prefix and body alignment.</summary>
    private const int PrefixBytes = sizeof(long);

    /// <summary>First decompressed length beyond the 256 MiB allocation bound.</summary>
    private const long ExcessiveLength = (256L * 1024 * 1024) + 1;

    /// <summary>Independent single-segment Zstandard raw block containing integer seven.</summary>
    private const string IntegerFrame = "28B52FFD200421000007000000";

    /// <summary>Accepts an empty validity buffer encoded as only a zero-length prefix.</summary>
    /// <param name="codec">Per-buffer codec.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments((byte)0)]
    [Arguments(ZstandardCodec)]
    public async Task ReadsPrefixOnlyValidityAsync(byte codec)
    {
        const int slots = 3;
        var body = new byte[slots * PrefixBytes];
        BinaryPrimitives.WriteInt64LittleEndian(body.AsSpan(PrefixBytes), -1);
        var batch = Batch(1, [1, 0], [0, PrefixBytes, PrefixBytes, PrefixBytes + sizeof(int)]);
        batch[CompressionSlot] = new SortedDictionary<int, object> { [0] = codec };
        await using var stream = new MemoryStream(IntStream(false, batch, body));
        var results = await ArrowIpcTests.ReadAllAsync(stream, CancellationToken.None);
        await Assert.That(results.Count).IsEqualTo(1);
    }

    /// <summary>Rejects unknown codecs before decoding any buffer.</summary>
    /// <param name="codec">Unsupported codec discriminator.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments((byte)2)]
    [Arguments(byte.MaxValue)]
    public async Task RejectsUnsupportedCodecAsync(byte codec) =>
        await Assert.That(() => ReadAsync(Prefix(sizeof(int), IntegerFrame), codec)).Throws<NotSupportedException>();

    /// <summary>Rejects compression methods other than per-buffer compression.</summary>
    /// <param name="method">Unsupported compression method.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments((byte)1)]
    [Arguments(byte.MaxValue)]
    public async Task RejectsUnsupportedMethodAsync(byte method) =>
        await Assert.That(() => ReadAsync(Prefix(sizeof(int), IntegerFrame), ZstandardCodec, method)).Throws<NotSupportedException>();

    /// <summary>Rejects nonempty compressed buffers lacking a complete length prefix.</summary>
    /// <param name="length">Number of available prefix bytes.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    [Arguments(5)]
    [Arguments(6)]
    [Arguments(7)]
    public async Task RejectsTruncatedPrefixAsync(int length) =>
        await Assert.That(() => ReadAsync(new byte[length])).Throws<FormatException>();

    /// <summary>Rejects negative lengths other than the raw-buffer sentinel and excessive allocations.</summary>
    /// <param name="length">Invalid decompressed byte count.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(-2L)]
    [Arguments(long.MinValue)]
    [Arguments(ExcessiveLength)]
    [Arguments(long.MaxValue)]
    public async Task RejectsInvalidLengthAsync(long length) =>
        await Assert.That(() => ReadAsync(Prefix(length, IntegerFrame))).Throws<FormatException>();

    /// <summary>Translates corrupt or truncated Zstandard frames into IPC format errors.</summary>
    /// <param name="frame">Malformed independent compressed bytes.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("00B52FFD200421000007000000")]
    [Arguments("28B52FFD2004210000070000")]
    [Arguments("28B52FFD20")]
    public async Task RejectsMalformedFrameAsync(string frame) =>
        await Assert.That(() => ReadAsync(Prefix(sizeof(int), frame))).Throws<FormatException>();

    /// <summary>Rejects a valid frame whose output is shorter than the IPC length prefix declares.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsDecompressedLengthMismatchAsync() =>
        await Assert.That(static () => ReadAsync(Prefix(PrefixBytes, IntegerFrame))).Throws<FormatException>();

    /// <summary>Prepends an independent signed decompressed byte count.</summary>
    /// <param name="length">Declared output length.</param>
    /// <param name="frame">Hexadecimal Zstandard frame.</param>
    /// <returns>Encoded compressed Arrow buffer.</returns>
    private static byte[] Prefix(long length, string frame)
    {
        var data = Convert.FromHexString(frame);
        var buffer = new byte[PrefixBytes + data.Length];
        BinaryPrimitives.WriteInt64LittleEndian(buffer, length);
        data.CopyTo(buffer, PrefixBytes);
        return buffer;
    }

    /// <summary>Reads one hand-built compressed integer batch through the public IPC reader.</summary>
    /// <param name="buffer">Value buffer bytes.</param>
    /// <param name="codec">Compression codec.</param>
    /// <param name="method">Compression method.</param>
    /// <returns>Read completion.</returns>
    private static async Task ReadAsync(byte[] buffer, byte codec = ZstandardCodec, byte method = BufferMethod)
    {
        var body = new byte[(buffer.Length + PrefixBytes - 1) / PrefixBytes * PrefixBytes];
        buffer.CopyTo(body, 0);
        var batch = Batch(1, [1, 0], [0, 0, 0, buffer.Length]);
        batch[CompressionSlot] = new SortedDictionary<int, object> { [0] = codec, [MethodSlot] = method };
        await using var stream = new MemoryStream(IntStream(false, batch, body));
        _ = await ArrowIpcTests.ReadAllAsync(stream, CancellationToken.None);
    }
}
