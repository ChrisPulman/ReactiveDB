// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Text;
using static ReactiveDB.Tests.ArrowFlatBuilder;

namespace ReactiveDB.Tests;

/// <summary>Reads independently encoded views across several external buffers.</summary>
public sealed class ArrowMultiBufferViewTests
{
    /// <summary>Binary-view union identifier.</summary>
    private const byte BinaryView = 23;

    /// <summary>UTF-8-view union identifier.</summary>
    private const byte Utf8View = 24;

    /// <summary>Number of logical rows.</summary>
    private const int RowCount = 4;

    /// <summary>Width of each view descriptor.</summary>
    private const int ViewWidth = 16;

    /// <summary>Descriptor prefix position and width.</summary>
    private const int PrefixWidth = 4;

    /// <summary>Descriptor external buffer index position.</summary>
    private const int BufferIndexOffset = 8;

    /// <summary>Descriptor external byte offset position.</summary>
    private const int DataOffset = 12;

    /// <summary>Unused leading bytes in each external buffer.</summary>
    private const int LeadingBytes = 3;

    /// <summary>Record batch variadic buffer counts slot.</summary>
    private const int VariadicCountsField = 4;

    /// <summary>Number of external data buffers.</summary>
    private const int ExternalBufferCount = 2;

    /// <summary>Index of the repeated value.</summary>
    private const int RepeatedRow = 2;

    /// <summary>Index of the null row.</summary>
    private const int NullRow = 3;

    /// <summary>Validity bits for three nonnull rows.</summary>
    private const byte Validity = 7;

    /// <summary>Replacement byte for isolation checks.</summary>
    private const byte Mutation = 255;

    /// <summary>First external value.</summary>
    private const string First = "first-buffer-value";

    /// <summary>Second external value.</summary>
    private const string Second = "second-buffer-value";

    /// <summary>Column name.</summary>
    private const string Column = "v";

    /// <summary>Resolves out-of-order ranges, repeats, and ignores a null descriptor through both APIs.</summary>
    /// <param name="kind">View type identifier.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(BinaryView)]
    [Arguments(Utf8View)]
    public async Task ReadsMultipleExternalBuffers(byte kind)
    {
        var bytes = CreateStream(kind);
        await using var batchStream = new MemoryStream(bytes);
        var batch = await ArrowIpc.ReadBatchesAsync(batchStream, CancellationToken.None).SingleAsync();
        await Assert.That(batch.Length).IsEqualTo(RowCount);
        await CheckValue(batch.GetValue(0, 0), kind, Second);
        await CheckValue(batch.GetValue(1, 0), kind, First);
        await CheckValue(batch.GetValue(RepeatedRow, 0), kind, Second);
        await Assert.That(batch.GetValue(NullRow, 0)).IsNull();
        if (kind == BinaryView)
        {
            ((byte[])batch.GetValue(0, 0)!)[0] = Mutation;
            await CheckValue(batch.GetValue(RepeatedRow, 0), kind, Second);
        }

        await using var rowStream = new MemoryStream(bytes);
        var rows = await ArrowIpc.ReadStreamAsync(rowStream, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await CheckValue(rows[0][Column], kind, Second);
        await CheckValue(rows[1][Column], kind, First);
        await CheckValue(rows[RepeatedRow][Column], kind, Second);
        await Assert.That(rows[NullRow][Column]).IsNull();
        if (kind != BinaryView)
        {
            return;
        }

        ((byte[])rows[0][Column]!)[0] = Mutation;
        await CheckValue(rows[RepeatedRow][Column], kind, Second);
    }

    /// <summary>Compares the decoded value with its expected text or bytes.</summary>
    /// <param name="value">Decoded value.</param>
    /// <param name="kind">View type identifier.</param>
    /// <param name="expected">Expected payload.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckValue(object? value, byte kind, string expected)
    {
        if (kind == Utf8View)
        {
            await Assert.That(value).IsEqualTo(expected);
        }
        else
        {
            await Assert.That(((byte[])value!).SequenceEqual(Encoding.UTF8.GetBytes(expected))).IsTrue();
        }
    }

    /// <summary>Builds a stream with two external buffers and a poisoned null slot.</summary>
    /// <param name="kind">View type identifier.</param>
    /// <returns>Independent Arrow IPC bytes.</returns>
    private static byte[] CreateStream(byte kind)
    {
        var views = new byte[RowCount * ViewWidth];
        WriteView(views.AsSpan(0, ViewWidth), Second, 1);
        WriteView(views.AsSpan(ViewWidth, ViewWidth), First, 0);
        WriteView(views.AsSpan(RepeatedRow * ViewWidth, ViewWidth), Second, 1);
        views.AsSpan(NullRow * ViewWidth, ViewWidth).Fill(byte.MaxValue);
        List<byte> body = [];
        List<long> buffers = [];
        AppendBuffer(body, buffers, [Validity]);
        AppendBuffer(body, buffers, views);
        AppendBuffer(body, buffers, [.. new byte[LeadingBytes], .. "first-buffer-value"u8]);
        AppendBuffer(body, buffers, [.. new byte[LeadingBytes], .. "second-buffer-value"u8]);
        var batch = Batch(RowCount, [RowCount, 1], [.. buffers]);
        batch[VariadicCountsField] = new ReadOnlyMemory<long>([ExternalBufferCount]);
        return [.. SchemaFrame(Field(Column, kind, true)), .. BatchFrame(batch, [.. body])];
    }

    /// <summary>Writes an external view with its required four-byte prefix.</summary>
    /// <param name="view">Destination descriptor.</param>
    /// <param name="value">External payload.</param>
    /// <param name="bufferIndex">External buffer index.</param>
    private static void WriteView(Span<byte> view, string value, int bufferIndex)
    {
        var payload = Encoding.UTF8.GetBytes(value);
        BinaryPrimitives.WriteInt32LittleEndian(view, payload.Length);
        payload.AsSpan(0, PrefixWidth).CopyTo(view[PrefixWidth..]);
        BinaryPrimitives.WriteInt32LittleEndian(view[BufferIndexOffset..], bufferIndex);
        BinaryPrimitives.WriteInt32LittleEndian(view[DataOffset..], LeadingBytes);
    }

    /// <summary>Appends a body buffer with Arrow alignment.</summary>
    /// <param name="body">Body bytes.</param>
    /// <param name="buffers">Offset and length pairs.</param>
    /// <param name="bytes">Buffer payload.</param>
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
