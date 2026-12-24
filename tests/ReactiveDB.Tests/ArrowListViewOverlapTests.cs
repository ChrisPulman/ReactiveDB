// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using static ReactiveDB.Tests.ArrowFlatBuilder;

namespace ReactiveDB.Tests;

/// <summary>Checks overlapping list views using independently encoded binary children.</summary>
public sealed class ArrowListViewOverlapTests
{
    /// <summary>Arrow list-view type identifier.</summary>
    private const byte ListViewType = 25;

    /// <summary>Arrow large-list-view type identifier.</summary>
    private const byte LargeListViewType = 26;

    /// <summary>Arrow binary type identifier.</summary>
    private const byte BinaryType = 4;

    /// <summary>Schema field children slot.</summary>
    private const int ChildrenField = 5;

    /// <summary>Public column name.</summary>
    private const string Column = "items";

    /// <summary>Slots in each nonnull view.</summary>
    private const int ViewLength = 2;

    /// <summary>Number of parent rows.</summary>
    private const int ParentCount = 3;

    /// <summary>Number of physical binary children.</summary>
    private const int ChildCount = 3;

    /// <summary>Visible slots across the two nonnull overlapping views.</summary>
    private const int VisibleSlots = 4;

    /// <summary>Parents, physical children, and visible slots consume this exact budget.</summary>
    private const int CellBudget = ParentCount + ChildCount + VisibleSlots;

    /// <summary>Byte shared by the two logical views.</summary>
    private const byte SharedByte = 20;

    /// <summary>Byte at the beginning of the physical child array.</summary>
    private const byte FirstByte = 10;

    /// <summary>Byte at the end of the physical child array.</summary>
    private const byte LastByte = 30;

    /// <summary>Mutation applied to a returned binary value.</summary>
    private const byte MutatedByte = 99;

    /// <summary>Validity bits for the first two parents.</summary>
    private const byte ParentValidity = 3;

    /// <summary>Rejects overlapping binary expansion before copying beyond the remaining byte allowance.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsExpansionPastBudget()
    {
        var bytes = new byte[ViewLength];
        var remaining = 1L;
        await Assert.That(() => ArrowIpc.CopyNested(bytes, ref remaining)).Throws<InvalidDataException>();
    }

    /// <summary>Row reading isolates overlapping binary values and ignores invalid null-parent ranges.</summary>
    /// <param name="kind">List-view type identifier.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(ListViewType)]
    [Arguments(LargeListViewType)]
    public async Task RowReaderCopiesOverlappingBinaryChildren(byte kind)
    {
        await using var input = new MemoryStream(CreateStream(kind));
        await using var rows = ArrowIpc.ReadStreamAsync(input, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(await rows.MoveNextAsync()).IsTrue();
        var first = (object?[])rows.Current[Column]!;
        await Assert.That(first.Length).IsEqualTo(ViewLength);
        await Assert.That(((byte[])first[0]!)[0]).IsEqualTo(SharedByte);
        await Assert.That(((byte[])first[1]!)[0]).IsEqualTo(LastByte);
        ((byte[])first[0]!)[0] = MutatedByte;
        await Assert.That(await rows.MoveNextAsync()).IsTrue();
        var second = (object?[])rows.Current[Column]!;
        await Assert.That(second.Length).IsEqualTo(ViewLength);
        await Assert.That(((byte[])second[0]!)[0]).IsEqualTo(FirstByte);
        await Assert.That(((byte[])second[1]!)[0]).IsEqualTo(SharedByte);
        await Assert.That(await rows.MoveNextAsync()).IsTrue();
        await Assert.That(rows.Current[Column]).IsNull();
        await Assert.That(await rows.MoveNextAsync()).IsFalse();
    }

    /// <summary>Charges physical children, visible view slots, and null parents exactly once.</summary>
    /// <param name="kind">List-view type identifier.</param>
    /// <param name="budget">Available decoded cells.</param>
    /// <param name="accepted">Whether the budget is sufficient.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(ListViewType, CellBudget, true)]
    [Arguments(LargeListViewType, CellBudget, true)]
    [Arguments(ListViewType, CellBudget - 1, false)]
    [Arguments(LargeListViewType, CellBudget - 1, false)]
    public async Task ChargesOverlappingViewSlots(byte kind, int budget, bool accepted)
    {
        var bytes = CreateStream(kind);
        await using var input = new MemoryStream(bytes);
        var limits = new ArrowReadLimits(bytes.Length, ParentCount, budget);
        await using var batches = ArrowIpc.ReadBatchesAsync(input, limits, CancellationToken.None).GetAsyncEnumerator();
        if (!accepted)
        {
            await Assert.That(async () => await batches.MoveNextAsync()).Throws<InvalidDataException>();
            return;
        }

        await Assert.That(await batches.MoveNextAsync()).IsTrue();
        await Assert.That(batches.Current.Length).IsEqualTo(ParentCount);
        await Assert.That(batches.Current.GetValue(ParentCount - 1, 0)).IsNull();
        await Assert.That(await batches.MoveNextAsync()).IsFalse();
    }

    /// <summary>Encodes nonmonotonic overlapping views and an invalid range under a null parent.</summary>
    /// <param name="kind">List-view type identifier.</param>
    /// <returns>The independent IPC stream.</returns>
    private static byte[] CreateStream(byte kind)
    {
        var field = Field(Column, kind, true);
        field[ChildrenField] = new[] { Field("item", BinaryType, true) };
        List<byte> body = [];
        List<long> buffers = [];
        AppendBuffer(body, buffers, [ParentValidity]);
        AppendBuffer(body, buffers, EncodeOffsets(kind, [1, 0, -1]));
        AppendBuffer(body, buffers, EncodeOffsets(kind, [ViewLength, ViewLength, -1]));
        AppendBuffer(body, buffers, []);
        AppendBuffer(body, buffers, EncodeOffsets(ListViewType, [0, 1, ChildCount - 1, ChildCount]));
        AppendBuffer(body, buffers, [FirstByte, SharedByte, LastByte]);
        return [.. SchemaFrame(field), .. BatchFrame(Batch(ParentCount, [ParentCount, 1, ChildCount, 0], [.. buffers]), [.. body])];
    }

    /// <summary>Encodes offsets at the width selected by the view type.</summary>
    /// <param name="kind">List-view type identifier.</param>
    /// <param name="values">Offset or size values.</param>
    /// <returns>The encoded buffer.</returns>
    private static byte[] EncodeOffsets(byte kind, long[] values)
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

        return bytes;
    }

    /// <summary>Appends one buffer with Arrow body alignment.</summary>
    /// <param name="body">Body bytes.</param>
    /// <param name="buffers">Buffer descriptors.</param>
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
}
