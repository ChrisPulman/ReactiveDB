// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using static ReactiveDB.Tests.ArrowFlatBuilder;

namespace ReactiveDB.Tests;

/// <summary>Checks byte-view limits before oversized logical or encoded values are allocated.</summary>
public sealed class ArrowByteViewLimitTests
{
    /// <summary>Arrow binary-view type identifier.</summary>
    private const byte BinaryViewType = 23;

    /// <summary>Record-batch variadic buffer-count vector field.</summary>
    private const int VariadicField = 4;

    /// <summary>Width in bytes of an Arrow view descriptor.</summary>
    private const int ViewWidth = 16;

    /// <summary>Number of binary views needed to exceed the logical byte limit.</summary>
    private const int ReadRows = 4_097;

    /// <summary>Number of rows in a writer batch.</summary>
    private const int WriteRows = 4_096;

    /// <summary>Size of the shared physical range in the read fixture.</summary>
    private const int ValueBytes = 65_536;

    /// <summary>Maximum allocation allowed while rejecting the over-limit batch.</summary>
    private const long AllocationCeiling = 16 * 1024 * 1024;

    /// <summary>Column name used by the test fixtures.</summary>
    private const string Column = "value";

    /// <summary>Rejects repeated references before allocating their expanded binary values.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task RejectsRepeatedBinaryViewExpansionBeforeAllocation()
    {
        var bytes = RepeatedBinaryViews();
        await using var input = new MemoryStream(bytes);
        await using var batches = ArrowIpc.ReadBatchesAsync(input, CancellationToken.None).GetAsyncEnumerator();

        // MemoryStream reads complete synchronously, so the decoder remains on this thread.
        var before = GC.GetAllocatedBytesForCurrentThread();
        var pending = batches.MoveNextAsync();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(pending.IsCompleted).IsTrue();
        await Assert.That(async () => await pending).Throws<InvalidDataException>();
        await Assert.That(allocated).IsLessThan(AllocationCeiling);
    }

    /// <summary>Rejects logical or physical writer size overflow before materializing the body.</summary>
    /// <param name="valueLength">ASCII bytes per repeated string.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(ValueBytes)]
    [Arguments(ValueBytes + 1)]
    public async Task RejectsOversizedUtf8ViewBatchBeforeAllocation(int valueLength)
    {
        IReadOnlyDictionary<string, object?> row = new Dictionary<string, object?> { [Column] = new string('a', valueLength) };
        var rows = Enumerable.Repeat(row, WriteRows).ToAsyncEnumerable();
        IReadOnlyDictionary<string, ArrowNestedType> schema = new Dictionary<string, ArrowNestedType> { [Column] = ArrowNestedType.Utf8View() };

        // Both the source and the destination complete synchronously.
        var before = GC.GetAllocatedBytesForCurrentThread();
        var pending = ArrowIpc.WriteNestedStreamAsync(rows, schema, Stream.Null, CancellationToken.None);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(pending.IsCompleted).IsTrue();
        await Assert.That(async () => await pending).Throws<InvalidDataException>();
        await Assert.That(allocated).IsLessThan(AllocationCeiling);
    }

    /// <summary>Checks that the second column cannot reuse the first column's logical byte allowance.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task SharesExpansionBudgetAcrossColumns()
    {
        const int width = WriteRows * ViewWidth;
        var body = new byte[width + width + ValueBytes];
        BinaryPrimitives.WriteInt32LittleEndian(body, 1);
        for (var index = 0; index < WriteRows; index++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(width + (index * ViewWidth)), ValueBytes);
        }

        var first = Field(Column, BinaryViewType, true);
        var second = Field("repeated", BinaryViewType, true);
        var batch = Batch(WriteRows, [WriteRows, 0, WriteRows, 0], [0, 0, 0, width, width, 0, width, width, width + width, ValueBytes]);
        batch[VariadicField] = new ReadOnlyMemory<long>([0, 1]);
        await using var stream = new MemoryStream([.. SchemaFrame(first, second), .. BatchFrame(batch, body)]);
        await using var reader = ArrowIpc.ReadBatchesAsync(stream, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(async () => await reader.MoveNextAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Builds a stream whose views all reference one physical buffer range.</summary>
    /// <returns>An independently encoded Arrow IPC stream.</returns>
    private static byte[] RepeatedBinaryViews()
    {
        var views = new byte[ReadRows * ViewWidth];
        for (var index = 0; index < ReadRows; index++)
        {
            // Zero prefix, buffer index, and offset all match the shared zero-filled buffer.
            BinaryPrimitives.WriteInt32LittleEndian(views.AsSpan(index * ViewWidth), ValueBytes);
        }

        var body = new byte[views.Length + ValueBytes];
        views.CopyTo(body, 0);
        var batch = Batch(ReadRows, [ReadRows, 0], [0, 0, 0, views.Length, views.Length, ValueBytes]);
        batch[VariadicField] = new ReadOnlyMemory<long>([1]);
        return [.. SchemaFrame(Field(Column, BinaryViewType, true)), .. BatchFrame(batch, body)];
    }
}
