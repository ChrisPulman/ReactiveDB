// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using static ReactiveDB.Tests.ArrowFlatBuilder;

namespace ReactiveDB.Tests;

/// <summary>Checks buffer consumption across mixed wide and ordinary Arrow fields.</summary>
public sealed class ArrowWideMixedTests
{
    /// <summary>Ordinary integer sentinel following fixed binary data.</summary>
    private const byte NumberSentinel = 42;

    /// <summary>Reads every field after variable and fixed width binary buffers.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task MixedFields_PreserveBufferAlignment()
    {
        await using var input = new MemoryStream(CreateStream(false));
        var rows = await ArrowIpcTests.ReadAllAsync(input, CancellationToken.None);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0]["text"]).IsEqualTo("hi");
        await Assert.That(Convert.ToHexString((byte[])rows[0]["fixed"]!)).IsEqualTo("AABB");
        await Assert.That(rows[0]["number"]).IsEqualTo((int)NumberSentinel);
        await Assert.That(Convert.ToHexString((byte[])rows[0]["binary"]!)).IsEqualTo("CC");
        await Assert.That(rows[0]["tail"]).IsEqualTo("z");
    }

    /// <summary>Rejects a missing buffer even when preceding wide fields are complete.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task MixedFields_MissingFinalBuffer_ThrowsFormatException()
    {
        await using var input = new MemoryStream(CreateStream(true));
        await Assert.That(async () => await ArrowIpcTests.ReadAllAsync(input, CancellationToken.None)).Throws<FormatException>();
    }

    /// <summary>Builds independent schema and record batch frames with aligned physical buffers.</summary>
    /// <param name="missingBuffer">Whether to omit the final buffer descriptor.</param>
    /// <returns>IPC stream bytes.</returns>
    private static byte[] CreateStream(bool missingBuffer)
    {
        const int typeField = 3;
        const int fixedWidth = 2;
        const int descriptorWidth = 2;
        const byte largeUtf8 = 20;
        const byte fixedBinary = 15;
        const byte largeBinary = 19;
        const byte utf8 = 5;
        const int bits = 32;
        const int alignment = 8;
        var fixedField = Field("fixed", fixedBinary, false);
        ((SortedDictionary<int, object>)fixedField[typeField]).Add(0, fixedWidth);
        var body = new List<byte>();
        var buffers = new List<long>();
        Add([], body, buffers);
        Add(WideOffsets(fixedWidth), body, buffers);
        Add([(byte)'h', (byte)'i'], body, buffers);
        Add([], body, buffers);
        Add([0xAA, 0xBB], body, buffers);
        Add([], body, buffers);
        Add([NumberSentinel, 0, 0, 0], body, buffers);
        Add([], body, buffers);
        Add(WideOffsets(1), body, buffers);
        Add([0xCC], body, buffers);
        Add([], body, buffers);
        Add([0, 0, 0, 0, 1, 0, 0, 0], body, buffers);
        Add([(byte)'z'], body, buffers);
        while (body.Count % alignment != 0)
        {
            body.Add(0);
        }

        if (missingBuffer)
        {
            buffers.RemoveRange(buffers.Count - descriptorWidth, descriptorWidth);
        }

        return
        [
            .. SchemaFrame(Field("text", largeUtf8, false), fixedField, IntField("number", bits, false), Field("binary", largeBinary, false), Field("tail", utf8, false)),
            .. BatchFrame(Batch(1, [1, 0, 1, 0, 1, 0, 1, 0, 1, 0], [.. buffers]), [.. body]),
        ];
    }

    /// <summary>Encodes the two offsets of one wide variable length value.</summary>
    /// <param name="length">Payload length.</param>
    /// <returns>Offset bytes.</returns>
    private static byte[] WideOffsets(long length)
    {
        const int offsetCount = 2;
        var result = new byte[sizeof(long) * offsetCount];
        BinaryPrimitives.WriteInt64LittleEndian(result.AsSpan(sizeof(long)), length);
        return result;
    }

    /// <summary>Appends a physical buffer at an eight byte boundary.</summary>
    /// <param name="data">Buffer bytes.</param>
    /// <param name="body">Record body.</param>
    /// <param name="buffers">Buffer descriptors.</param>
    private static void Add(byte[] data, List<byte> body, List<long> buffers)
    {
        const int alignment = 8;
        while (body.Count % alignment != 0)
        {
            body.Add(0);
        }

        buffers.Add(body.Count);
        buffers.Add(data.Length);
        body.AddRange(data);
    }
}
