// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using static ReactiveDB.Tests.ArrowFlatBuilder;

namespace ReactiveDB.Tests;

/// <summary>Checks nested field budgets and malformed nested record batches.</summary>
public sealed class ArrowNestedLimitsTests
{
    /// <summary>Arrow list type identifier.</summary>
    private const byte ListType = 12;

    /// <summary>Arrow large-list type identifier.</summary>
    private const byte LargeListType = 21;

    /// <summary>Arrow struct type identifier.</summary>
    private const byte StructType = 13;

    /// <summary>Arrow fixed-size-list type identifier.</summary>
    private const byte FixedListType = 16;

    /// <summary>Field children vector index.</summary>
    private const int ChildrenField = 5;

    /// <summary>Field type table index.</summary>
    private const int TypeField = 3;

    /// <summary>Number of elements required by the fixed-size list.</summary>
    private const int ListSize = 2;

    /// <summary>Number of bits in an integer element.</summary>
    private const int Int32Bits = 32;

    /// <summary>Number of rows in each fixture.</summary>
    private const int RowCount = 1;

    /// <summary>One parent list and two child elements consume three cells.</summary>
    private const int CellCount = 3;

    /// <summary>Accepts the exact budget for the parent and both child elements.</summary>
    /// <param name="kind">List type identifier.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(ListType)]
    [Arguments(LargeListType)]
    [Arguments(FixedListType)]
    public async Task AcceptsExactNestedCellBudget(byte kind)
    {
        var bytes = CreateStream(kind, RowCount, ListSize, [0, ListSize]);
        await using var input = new MemoryStream(bytes);
        var limits = new ArrowReadLimits(bytes.Length, RowCount, CellCount);
        await using var batches = ArrowIpc.ReadBatchesAsync(input, limits, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(await batches.MoveNextAsync()).IsTrue();
        await Assert.That(batches.Current.Length).IsEqualTo(RowCount);
        await Assert.That(await batches.MoveNextAsync()).IsFalse();
    }

    /// <summary>Rejects a budget that covers the parent but omits one child element.</summary>
    /// <param name="kind">List type identifier.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(ListType)]
    [Arguments(LargeListType)]
    [Arguments(FixedListType)]
    public async Task RejectsShortNestedCellBudget(byte kind)
    {
        var bytes = CreateStream(kind, RowCount, ListSize, [0, ListSize]);
        await using var input = new MemoryStream(bytes);
        var limits = new ArrowReadLimits(bytes.Length, RowCount, CellCount - 1);
        await using var batches = ArrowIpc.ReadBatchesAsync(input, limits, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(async () => await batches.MoveNextAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Rejects negative or mismatched parent and child node lengths.</summary>
    /// <param name="parentLength">Declared parent node length.</param>
    /// <param name="childLength">Declared child node length.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(-1, ListSize)]
    [Arguments(2, ListSize)]
    [Arguments(RowCount, -1)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task RejectsInvalidNodeLengths(int parentLength, int childLength) =>
        AssertRejectedAsync(CreateStream(ListType, parentLength, childLength, [0, ListSize]));

    /// <summary>Rejects negative, descending, out-of-range and truncated list offsets at either width.</summary>
    /// <param name="kind">List type identifier.</param>
    /// <param name="start">First offset.</param>
    /// <param name="end">Final offset.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(ListType, -1L, 0L)]
    [Arguments(ListType, 1L, 0L)]
    [Arguments(ListType, 0L, 3L)]
    [Arguments(LargeListType, -1L, 0L)]
    [Arguments(LargeListType, 1L, 0L)]
    [Arguments(LargeListType, 0L, 3L)]
    [Arguments(LargeListType, 0L, 2_147_483_648L)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task RejectsInvalidOffsets(byte kind, long start, long end) =>
        AssertRejectedAsync(CreateStream(kind, RowCount, ListSize, [start, end]));

    /// <summary>Rejects a list offsets buffer without the final offset.</summary>
    /// <param name="kind">List type identifier.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(ListType)]
    [Arguments(LargeListType)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task RejectsTruncatedOffsets(byte kind) =>
        AssertRejectedAsync(CreateStream(kind, RowCount, ListSize, [0]));

    /// <summary>Requires the fixed-size-list child to contain exactly size times parent length.</summary>
    /// <param name="childLength">Declared child node length.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(3)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task RejectsWrongFixedListChildLength(int childLength) =>
        AssertRejectedAsync(CreateStream(FixedListType, RowCount, childLength, []));

    /// <summary>Accepts an empty offsets buffer for a zero-row list batch.</summary>
    /// <param name="kind">List type identifier.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(ListType)]
    [Arguments(LargeListType)]
    public async Task AcceptsEmptyOffsetsForEmptyListBatch(byte kind)
    {
        var bytes = CreateStream(kind, 0, 0, [], 0);
        await using var input = new MemoryStream(bytes);
        await using var batches = ArrowIpc.ReadBatchesAsync(input, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(await batches.MoveNextAsync()).IsTrue();
        await Assert.That(batches.Current.Length).IsEqualTo(0);
        await Assert.That(await batches.MoveNextAsync()).IsFalse();
    }

    /// <summary>Rejects struct children whose length differs from their parent.</summary>
    /// <param name="childLength">Declared child node length.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(ListSize)]
    public Task RejectsWrongStructChildLength(int childLength)
    {
        var field = Field("v", StructType, true);
        field[ChildrenField] = new[] { IntField("item", Int32Bits, true) };
        List<byte> body = [];
        List<long> buffers = [];
        AppendBuffer(body, buffers, []);
        AppendBuffer(body, buffers, []);
        AppendBuffer(body, buffers, new byte[ListSize * sizeof(int)]);
        byte[] bytes = [.. SchemaFrame(field), .. BatchFrame(Batch(RowCount, [RowCount, 0, childLength, 0], [.. buffers]), [.. body])];
        return AssertRejectedAsync(bytes);
    }

    /// <summary>Builds one nested list batch with controllable metadata and offsets.</summary>
    /// <param name="kind">List type identifier.</param>
    /// <param name="parentLength">Declared parent node length.</param>
    /// <param name="childLength">Declared child node length.</param>
    /// <param name="offsets">Physical list offsets.</param>
    /// <param name="rows">Declared record batch row count.</param>
    /// <returns>The encoded stream.</returns>
    private static byte[] CreateStream(byte kind, int parentLength, int childLength, long[] offsets, int rows = RowCount)
    {
        var field = Field("v", kind, true);
        field[ChildrenField] = new[] { IntField("item", Int32Bits, true) };
        if (kind == FixedListType)
        {
            ((SortedDictionary<int, object>)field[TypeField])[0] = ListSize;
        }

        List<byte> body = [];
        List<long> buffers = [];
        AppendBuffer(body, buffers, []);
        if (kind != FixedListType)
        {
            var width = kind == LargeListType ? sizeof(long) : sizeof(int);
            var rawOffsets = new byte[offsets.Length * width];
            for (var index = 0; index < offsets.Length; index++)
            {
                if (kind == LargeListType)
                {
                    BinaryPrimitives.WriteInt64LittleEndian(rawOffsets.AsSpan(index * width), offsets[index]);
                }
                else
                {
                    BinaryPrimitives.WriteInt32LittleEndian(rawOffsets.AsSpan(index * width), checked((int)offsets[index]));
                }
            }

            AppendBuffer(body, buffers, rawOffsets);
        }

        AppendBuffer(body, buffers, []);
        AppendBuffer(body, buffers, new byte[Math.Max(ListSize, childLength) * sizeof(int)]);
        return [.. SchemaFrame(field), .. BatchFrame(Batch(rows, [parentLength, 0, childLength, 0], [.. buffers]), [.. body])];
    }

    /// <summary>Appends one padded body buffer and its unpadded descriptor.</summary>
    /// <param name="body">Body bytes.</param>
    /// <param name="buffers">Buffer offset and length pairs.</param>
    /// <param name="bytes">Buffer contents.</param>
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

    /// <summary>Asserts malformed input is rejected before a batch is exposed.</summary>
    /// <param name="bytes">Encoded malformed stream.</param>
    /// <returns>The assertion task.</returns>
    private static async Task AssertRejectedAsync(byte[] bytes)
    {
        await using var input = new MemoryStream(bytes);
        await using var batches = ArrowIpc.ReadBatchesAsync(input, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(async () => await batches.MoveNextAsync()).Throws<FormatException>();
    }
}
