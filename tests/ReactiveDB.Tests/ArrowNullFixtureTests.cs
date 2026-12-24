// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using static ReactiveDB.Tests.ArrowFlatBuilder;

namespace ReactiveDB.Tests;

/// <summary>Validates independently encoded Arrow Null metadata and batches.</summary>
public sealed class ArrowNullFixtureTests
{
    /// <summary>The Arrow Null union tag.</summary>
    private const byte NullTag = 1;

    /// <summary>The field slot containing the type descriptor.</summary>
    private const int TypeTableSlot = 3;

    /// <summary>The number of rows in a fixture batch.</summary>
    private const long RowCount = 2;

    /// <summary>The alignment of an Arrow message body.</summary>
    private const int BodyAlignment = sizeof(long);

    /// <summary>Reads Null cells from a batch having no physical buffers.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task Read_NullWithoutBuffers_ReturnsNullCells()
    {
        await using var input = new MemoryStream(CreateStream(RowCount, [], []));
        var rows = await ArrowIpcTests.ReadAllAsync(input, CancellationToken.None);
        await Assert.That(rows.Count).IsEqualTo((int)RowCount);
        foreach (var row in rows)
        {
            await Assert.That(row["v"]).IsNull();
        }
    }

    /// <summary>Requires the empty Null type descriptor to be present.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task Read_MissingNullDescriptor_ThrowsFormatException()
    {
        var field = Field("v", NullTag, true);
        _ = field.Remove(TypeTableSlot);
        await AssertRejectedAsync(SchemaFrame(field));
    }

    /// <summary>Rejects a Null node whose null count differs from its length.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task Read_IncorrectNullCount_ThrowsFormatException() =>
        AssertRejectedAsync(CreateStream(RowCount - 1, [], []));

    /// <summary>Rejects a physical buffer entry for a Null field.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task Read_NullWithBufferEntry_ThrowsFormatException() =>
        AssertRejectedAsync(CreateStream(RowCount, [0, 0], []));

    /// <summary>Rejects unreferenced body bytes when only Null fields exist.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task Read_NullWithUnreferencedBody_ThrowsFormatException() =>
        AssertRejectedAsync(CreateStream(RowCount, [], new byte[BodyAlignment]));

    /// <summary>Creates a Null batch without invoking the production writer.</summary>
    /// <param name="nullCount">The declared number of null cells.</param>
    /// <param name="buffers">Flattened buffer offset and length pairs.</param>
    /// <param name="body">The physical message body.</param>
    /// <returns>The encoded stream.</returns>
    private static byte[] CreateStream(long nullCount, long[] buffers, byte[] body) =>
        [.. SchemaFrame(Field("v", NullTag, true)), .. BatchFrame(Batch(RowCount, [RowCount, nullCount], buffers), body)];

    /// <summary>Asserts that the independent malformed stream is rejected.</summary>
    /// <param name="bytes">The encoded stream.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertRejectedAsync(byte[] bytes)
    {
        await using var input = new MemoryStream(bytes);
        await Assert.That(() => ArrowIpcTests.ReadAllAsync(input, CancellationToken.None)).Throws<FormatException>();
    }
}
