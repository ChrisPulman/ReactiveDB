// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using static ReactiveDB.Tests.ArrowFlatBuilder;

namespace ReactiveDB.Tests;

/// <summary>Validates independently encoded run-end encoded record batches.</summary>
public sealed class ArrowRunInvalidTests
{
    /// <summary>Arrow run-end encoded union tag.</summary>
    private const byte RunEndEncodedType = 22;

    /// <summary>Field children slot.</summary>
    private const int ChildrenField = 5;

    /// <summary>Bits in a byte.</summary>
    private const int BitsPerByte = 8;

    /// <summary>Signed short run-end bit width.</summary>
    private const int Int16Bits = 16;

    /// <summary>Signed integer run-end bit width.</summary>
    private const int Int32Bits = 32;

    /// <summary>First valid physical run end.</summary>
    private const int FirstRunEnd = 2;

    /// <summary>Second fixture value.</summary>
    private const int SecondValue = 2;

    /// <summary>Third physical run end.</summary>
    private const int ThirdRunEnd = 3;

    /// <summary>Run end exceeding the logical array.</summary>
    private const int ExcessiveRunEnd = 5;

    /// <summary>Logical row count used by fixtures.</summary>
    private const int RowCount = 4;

    /// <summary>Accepts a bufferless parent and signed run ends at every supported width.</summary>
    /// <param name="bits">Run-end integer width.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(16)]
    [Arguments(32)]
    [Arguments(64)]
    public async Task ReadsValidRuns(int bits)
    {
        await using var input = new MemoryStream(CreateStream(bits, [FirstRunEnd, RowCount]));
        var rows = await ArrowIpcTests.ReadAllAsync(input, CancellationToken.None);
        await Assert.That(rows.Count).IsEqualTo(RowCount);
        await Assert.That(rows[0]["v"]).IsEqualTo(1);
        await Assert.That(rows[RowCount - 1]["v"]).IsEqualTo(SecondValue);
    }

    /// <summary>Rejects nonpositive, unordered, duplicate, mismatched, and oversized run ends.</summary>
    /// <param name="bits">Run-end integer width.</param>
    /// <param name="first">First run end.</param>
    /// <param name="last">Final run end.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(16, 0L, 4L)]
    [Arguments(32, -1L, 4L)]
    [Arguments(64, -1L, 4L)]
    [Arguments(16, 3L, 2L)]
    [Arguments(32, 3L, 2L)]
    [Arguments(64, 3L, 2L)]
    [Arguments(16, 4L, 4L)]
    [Arguments(32, 4L, 4L)]
    [Arguments(64, 4L, 4L)]
    [Arguments(16, 1L, 3L)]
    [Arguments(32, 1L, 5L)]
    [Arguments(64, 1L, long.MaxValue)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task RejectsInvalidRunEnds(int bits, long first, long last) => RejectAsync(CreateStream(bits, [first, last]));

    /// <summary>Rejects truncated run-end data at every supported width.</summary>
    /// <param name="bits">Run-end integer width.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(16)]
    [Arguments(32)]
    [Arguments(64)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task RejectsTruncatedRunEnds(int bits) => RejectAsync(CreateStream(bits, [FirstRunEnd, RowCount], trim: 1));

    /// <summary>Rejects more physical runs than logical rows.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task RejectsExcessiveRunCount() => RejectAsync(CreateStream(Int32Bits, [1, FirstRunEnd, ThirdRunEnd, RowCount, ExcessiveRunEnd]));

    /// <summary>Rejects a nonempty logical array without runs.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task RejectsMissingRuns() => RejectAsync(CreateStream(Int32Bits, []));

    /// <summary>Rejects physical runs for an empty logical array.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task RejectsRunsForEmptyArray() => RejectAsync(CreateStream(Int32Bits, [1], rowCount: 0));

    /// <summary>Rejects null counts on the bufferless parent.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task RejectsParentNullCount() => RejectAsync(CreateStream(Int32Bits, [FirstRunEnd, RowCount], parentNullCount: 1));

    /// <summary>Rejects children with different physical lengths.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task RejectsChildLengthMismatch() => RejectAsync(CreateStream(Int32Bits, [FirstRunEnd, RowCount], valueCount: 1));

    /// <summary>Rejects null run ends in the nonnullable first child.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task RejectsNullRunEnd() => RejectAsync(CreateStream(Int32Bits, [FirstRunEnd, RowCount], runNullCount: 1));

    /// <summary>Checks that malformed input is reported as a format error.</summary>
    /// <param name="bytes">Encoded IPC stream.</param>
    /// <returns>The assertion task.</returns>
    private static async Task RejectAsync(byte[] bytes)
    {
        await using var input = new MemoryStream(bytes);
        await using var batches = ArrowIpc.ReadBatchesAsync(input, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(async () => await batches.MoveNextAsync()).Throws<FormatException>();
    }

    /// <summary>Builds physical run children without adding parent buffers.</summary>
    /// <param name="bits">Signed run-end width.</param>
    /// <param name="ends">Physical run ends.</param>
    /// <param name="trim">Trailing run-end bytes to omit.</param>
    /// <param name="parentNullCount">Parent null count.</param>
    /// <param name="valueCount">Optional physical values length.</param>
    /// <param name="runNullCount">Run-end null count.</param>
    /// <param name="rowCount">Logical array length.</param>
    /// <returns>The independently encoded stream.</returns>
    private static byte[] CreateStream(int bits, long[] ends, int trim = 0, long parentNullCount = 0, int? valueCount = null, long runNullCount = 0, int rowCount = RowCount)
    {
        var field = Field("v", RunEndEncodedType, true);
        field[ChildrenField] = new[] { IntField("run_ends", bits, false), IntField("values", Int32Bits, true) };
        var width = bits / BitsPerByte;
        var data = new byte[ends.Length * width];
        for (var index = 0; index < ends.Length; index++)
        {
            var destination = data.AsSpan(index * width);
            switch (bits)
            {
                case Int16Bits:
                {
                    BinaryPrimitives.WriteInt16LittleEndian(destination, checked((short)ends[index]));
                    break;
                }

                case Int32Bits:
                {
                    BinaryPrimitives.WriteInt32LittleEndian(destination, checked((int)ends[index]));
                    break;
                }

                default:
                {
                    BinaryPrimitives.WriteInt64LittleEndian(destination, ends[index]);
                    break;
                }
            }
        }

        var count = valueCount ?? ends.Length;
        var values = new byte[count * sizeof(int)];
        for (var index = 0; index < count; index++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(values.AsSpan(index * sizeof(int)), index + 1);
        }

        List<byte> body = [];
        List<long> buffers = [];
        AppendBuffer(body, buffers, runNullCount == 0 ? [] : [0]);
        AppendBuffer(body, buffers, data[..(data.Length - trim)]);
        AppendBuffer(body, buffers, []);
        AppendBuffer(body, buffers, values);
        return [.. SchemaFrame(field), .. BatchFrame(Batch(rowCount, [rowCount, parentNullCount, ends.Length, runNullCount, count, 0], [.. buffers]), [.. body])];
    }

    /// <summary>Appends a physical child buffer and its descriptor.</summary>
    /// <param name="body">Message body.</param>
    /// <param name="buffers">Offset and length pairs.</param>
    /// <param name="data">Unpadded buffer bytes.</param>
    private static void AppendBuffer(List<byte> body, List<long> buffers, byte[] data)
    {
        buffers.Add(body.Count);
        buffers.Add(data.Length);
        body.AddRange(data);
        while (body.Count % sizeof(long) != 0)
        {
            body.Add(0);
        }
    }
}
