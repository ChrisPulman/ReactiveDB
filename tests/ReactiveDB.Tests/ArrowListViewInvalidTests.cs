// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using static ReactiveDB.Tests.ArrowFlatBuilder;

namespace ReactiveDB.Tests;

/// <summary>Checks independently encoded malformed list-view ranges and materialization limits.</summary>
public sealed class ArrowListViewInvalidTests
{
    /// <summary>Arrow list-view type identifier.</summary>
    private const byte ListViewType = 25;

    /// <summary>Arrow large-list-view type identifier.</summary>
    private const byte LargeListViewType = 26;

    /// <summary>Arrow Null type identifier.</summary>
    private const byte NullType = 1;

    /// <summary>Field children vector index.</summary>
    private const int ChildrenField = 5;

    /// <summary>Small physical child length for malformed ranges.</summary>
    private const int ChildLength = 2;

    /// <summary>Half the visible slot limit plus one, shared by two overlapping views.</summary>
    private const int OverlappingLength = 8_388_609;

    /// <summary>Rejects negative and out-of-bounds ranges at either offset width.</summary>
    /// <param name="kind">Arrow type identifier.</param>
    /// <param name="offset">View start offset.</param>
    /// <param name="size">View size.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(ListViewType, -1L, 1L)]
    [Arguments(ListViewType, 0L, -1L)]
    [Arguments(ListViewType, 3L, 0L)]
    [Arguments(ListViewType, 1L, 2L)]
    [Arguments(ListViewType, 0L, 3L)]
    [Arguments(LargeListViewType, -1L, 1L)]
    [Arguments(LargeListViewType, 0L, -1L)]
    [Arguments(LargeListViewType, 3L, 0L)]
    [Arguments(LargeListViewType, 1L, 2L)]
    [Arguments(LargeListViewType, 0L, 3L)]
    [Arguments(LargeListViewType, long.MaxValue, 1L)]
    [Arguments(LargeListViewType, 1L, long.MaxValue)]
    [Arguments(LargeListViewType, long.MaxValue, long.MaxValue)]
    public async Task RejectsInvalidRanges(byte kind, long offset, long size)
    {
        await using var input = new MemoryStream(CreateStream(kind, [offset], [size], ChildLength));
        await using var batches = ArrowIpc.ReadBatchesAsync(input, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(async () => await batches.MoveNextAsync()).Throws<FormatException>();
    }

    /// <summary>Requires one complete offset and size entry for each row.</summary>
    /// <param name="kind">Arrow type identifier.</param>
    /// <param name="truncateOffsets">Whether to truncate offsets instead of sizes.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(ListViewType, true)]
    [Arguments(ListViewType, false)]
    [Arguments(LargeListViewType, true)]
    [Arguments(LargeListViewType, false)]
    public async Task RejectsTruncatedRangeBuffers(byte kind, bool truncateOffsets)
    {
        var bytes = CreateStream(kind, [0], [1], ChildLength, truncateOffsets ? 1 : 0, truncateOffsets ? 0 : 1);
        await using var input = new MemoryStream(bytes);
        await using var batches = ArrowIpc.ReadBatchesAsync(input, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(async () => await batches.MoveNextAsync()).Throws<FormatException>();
    }

    /// <summary>Counts overlapping visible children before allocating materialized list values.</summary>
    /// <param name="kind">Arrow type identifier.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(ListViewType)]
    [Arguments(LargeListViewType)]
    public async Task RejectsOverlappingViewsAboveVisibleSlotLimit(byte kind)
    {
        var bytes = CreateStream(kind, [0, 0], [OverlappingLength, OverlappingLength], OverlappingLength);
        await using var input = new MemoryStream(bytes);
        await using var batches = ArrowIpc.ReadBatchesAsync(input, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(async () => await batches.MoveNextAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Builds a list-view batch with a bufferless Null child independently of the writer.</summary>
    /// <param name="kind">Arrow type identifier.</param>
    /// <param name="offsets">Physical offsets.</param>
    /// <param name="sizes">Physical sizes.</param>
    /// <param name="childLength">Declared Null child length.</param>
    /// <param name="offsetTrim">Bytes omitted from the offset buffer.</param>
    /// <param name="sizeTrim">Bytes omitted from the size buffer.</param>
    /// <returns>The encoded stream.</returns>
    private static byte[] CreateStream(byte kind, long[] offsets, long[] sizes, int childLength, int offsetTrim = 0, int sizeTrim = 0)
    {
        var field = Field("v", kind, true);
        field[ChildrenField] = new[] { Field("item", NullType, true) };
        List<byte> body = [];
        List<long> buffers = [];
        AppendBuffer(body, buffers, []);
        AppendBuffer(body, buffers, EncodeRanges(kind, offsets, offsetTrim));
        AppendBuffer(body, buffers, EncodeRanges(kind, sizes, sizeTrim));
        return [.. SchemaFrame(field), .. BatchFrame(Batch(offsets.Length, [offsets.Length, 0, childLength, childLength], [.. buffers]), [.. body])];
    }

    /// <summary>Encodes a range buffer and optionally removes trailing bytes.</summary>
    /// <param name="kind">Arrow type identifier.</param>
    /// <param name="values">Range entries.</param>
    /// <param name="trim">Number of trailing bytes omitted.</param>
    /// <returns>The physical buffer.</returns>
    private static byte[] EncodeRanges(byte kind, long[] values, int trim)
    {
        var width = kind == LargeListViewType ? sizeof(long) : sizeof(int);
        var bytes = new byte[values.Length * width];
        for (var index = 0; index < values.Length; index++)
        {
            if (kind == LargeListViewType)
            {
                BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(index * width), values[index]);
            }
            else
            {
                BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(index * width), checked((int)values[index]));
            }
        }

        return bytes[..(bytes.Length - trim)];
    }

    /// <summary>Appends a padded body buffer with its unpadded descriptor.</summary>
    /// <param name="body">Message body.</param>
    /// <param name="buffers">Buffer offset and length pairs.</param>
    /// <param name="bytes">Physical buffer contents.</param>
    private static void AppendBuffer(List<byte> body, List<long> buffers, byte[] bytes)
    {
        buffers.Add(body.Count);
        buffers.Add(bytes.Length);
        body.AddRange(bytes);
        while (body.Count % sizeof(long) != 0)
        {
            body.Add(0);
        }
    }
}
