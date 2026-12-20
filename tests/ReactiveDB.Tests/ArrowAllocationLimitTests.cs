// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using static ReactiveDB.Tests.ArrowFlatBuilder;

namespace ReactiveDB.Tests;

/// <summary>Checks that an oversized IPC declaration fails before requesting any payload bytes.</summary>
public sealed class ArrowAllocationLimitTests
{
    /// <summary>Valid aligned message length below both built-in allocation ceilings.</summary>
    private const int DeclaredBytes = 1_048_576;

    /// <summary>Rejects a schema length at the prefix without reading the schema.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsMetadataBeforeRead()
    {
        var prefix = new byte[sizeof(long)];
        BinaryPrimitives.WriteUInt32LittleEndian(prefix, uint.MaxValue);
        BinaryPrimitives.WriteInt32LittleEndian(prefix.AsSpan(sizeof(int)), DeclaredBytes);
        await RejectBeforePayloadAsync(prefix);
    }

    /// <summary>Rejects the body length immediately after decoding its record metadata.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsBodyBeforeRead()
    {
        const int bits = 32;
        var schema = SchemaFrame(IntField("value", bits, false));
        var batch = Batch(1, [1, 0], [0, 0, 0, sizeof(int)]);
        var metadata = Frame(Message(RecordBatchType, batch, DeclaredBytes), []);
        await RejectBeforePayloadAsync([.. schema, .. metadata]);
    }

    /// <summary>Leaves all but one declared byte in the budget and forbids even a partial payload read.</summary>
    /// <param name="header">Bytes up to the start of the forbidden payload.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task RejectBeforePayloadAsync(byte[] header)
    {
        await using var input = new HeaderStream(header);
        var limits = new ArrowReadLimits(header.Length + DeclaredBytes - 1, 1, 1);
        await using var iterator = ArrowIpc.ReadBatchesAsync(input, limits, CancellationToken.None).GetAsyncEnumerator();

        // The in-memory input completes synchronously, so the whole decode stays on this thread.
        var before = GC.GetAllocatedBytesForCurrentThread();
        var pending = iterator.MoveNextAsync();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(pending.IsCompleted).IsTrue();
        await Assert.That(async () => await pending).Throws<InvalidDataException>();
        await Assert.That(allocated).IsLessThan((long)DeclaredBytes);
        await Assert.That(input.Position).IsEqualTo((long)header.Length);
    }

    /// <summary>Forbids attempts to read beyond the framing on a sequential input.</summary>
    /// <param name="header">Only permitted bytes.</param>
    private sealed class HeaderStream(byte[] header) : MemoryStream(header)
    {
        /// <inheritdoc/>
        public override bool CanSeek => false;

        /// <inheritdoc/>
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (buffer.Length > Length - Position)
            {
                throw new InvalidOperationException("The decoder requested an over-budget Arrow payload.");
            }

            return base.ReadAsync(buffer, cancellationToken);
        }
    }
}
