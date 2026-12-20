// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Rejects index header and overflow pointer boundary errors.</summary>
public sealed class SqliteIndexHeaderTests
{
    /// <summary>Rejects invalid freeblock offsets and fragment counts.</summary>
    /// <param name="damage">The header field corruption.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments("freeblock-before-content")]
    [Arguments("freeblock-past-end")]
    [Arguments("fragments")]
    [Arguments("reserved-bytes")]
    public async Task RejectsMalformedHeader(string damage)
    {
        // Absolute offsets in the database header and root leaf page.
        const int freeblockOffset = 513;
        const int fragmentOffset = 519;
        const int reservedBytesOffset = 20;

        // Invalid values exceed the page boundaries or SQLite header limits.
        const ushort leafHeaderSize = 8;
        const ushort truncatedFreeblockStart = 509;
        const byte excessiveFragments = 61;
        var bytes = SqliteIndexFixtures.Small();
        switch (damage)
        {
            case "freeblock-before-content":
            {
                BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(freeblockOffset), leafHeaderSize);
                break;
            }

            case "freeblock-past-end":
            {
                BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(freeblockOffset), truncatedFreeblockStart);
                break;
            }

            case "fragments":
            {
                bytes[fragmentOffset] = excessiveFragments;
                break;
            }

            case "reserved-bytes":
            {
                // Reserve the last byte of each page. Move the sole schema cell to
                // keep page one valid, but leave the index cell in that reserved byte.
                const int schemaPointer = 108;
                const int schemaContent = 105;
                const int pageSize = 512;
                bytes[reservedBytesOffset] = 1;
                var start = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(schemaPointer));
                var shifted = (ushort)(start - 1);
                bytes.AsSpan(start, pageSize - start).CopyTo(bytes.AsSpan(shifted));
                BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(schemaContent), shifted);
                BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(schemaPointer), shifted);
                break;
            }
        }

        await RejectsAsync(bytes);
    }

    /// <summary>Rejects a zero content pointer on a page smaller than 64 KiB.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task RejectsInvalidSentinel()
    {
        const int contentOffset = 517;
        var bytes = SqliteIndexFixtures.Small();
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(contentOffset), 0);
        await RejectsAsync(bytes);
    }

    /// <summary>Checks freeblock sizes, cycles and overlap with an otherwise valid record.</summary>
    /// <param name="size">Declared freeblock size.</param>
    /// <param name="cycle">Whether the freeblock references itself.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0, false)]
    [Arguments(4, true)]
    [Arguments(5, false)]
    [Arguments(65_535, false)]
    public async Task RejectsDamagedFreeBlock(int size, bool cycle)
    {
        var bytes = WithFreeBlock((ushort)size, cycle);
        await RejectsAsync(bytes);
    }

    /// <summary>Checks a valid freeblock immediately before the live cell region.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsFragmentedPage()
    {
        const int count = 3;
        await using var stream = new MemoryStream(WithFreeBlock(sizeof(uint), false));
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var rows = await snapshot.ReadWithoutRowIdAsync("events", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(count);
    }

    /// <summary>Rejects a cell whose local payload fits but overflow pointer does not.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task RejectsTruncatedOverflowPointer()
    {
        // Absolute offsets for the root leaf header and first cell pointer.
        const int cellCountOffset = 515;
        const int contentOffset = 517;
        const int firstPointerOffset = 520;

        // A 600-byte payload has 92 local bytes, ending at page offset 510.
        const ushort cellStart = 416;
        const int payloadLengthOffset = 928;
        const byte payloadLengthHigh = 0x84;
        const byte payloadLengthLow = 0x58;
        var bytes = SqliteIndexFixtures.Overflow();
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(cellCountOffset), 1);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(contentOffset), cellStart);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(firstPointerOffset), cellStart);
        bytes[payloadLengthOffset] = payloadLengthHigh;
        bytes[payloadLengthOffset + 1] = payloadLengthLow;
        await RejectsAsync(bytes);
    }

    /// <summary>Extends the content area with one freeblock header.</summary>
    /// <param name="size">Declared block size.</param>
    /// <param name="cycle">Whether to link the block to itself.</param>
    /// <returns>Modified fixture.</returns>
    private static byte[] WithFreeBlock(ushort size, bool cycle)
    {
        const int pageSize = 512;
        const int contentOffset = 5;
        var bytes = SqliteIndexFixtures.Small();
        var page = bytes.AsSpan(pageSize);
        var content = BinaryPrimitives.ReadUInt16BigEndian(page[contentOffset..]);
        var start = (ushort)(content - sizeof(uint));
        BinaryPrimitives.WriteUInt16BigEndian(page[contentOffset..], start);
        BinaryPrimitives.WriteUInt16BigEndian(page[1..], start);
        BinaryPrimitives.WriteUInt16BigEndian(page[start..], cycle ? start : (ushort)0);
        BinaryPrimitives.WriteUInt16BigEndian(page[(start + sizeof(ushort))..], size);
        return bytes;
    }

    /// <summary>Enumerates the damaged table and verifies its rejection.</summary>
    /// <param name="bytes">The complete damaged database.</param>
    /// <returns>The asynchronous assertion.</returns>
    private static async Task RejectsAsync(byte[] bytes)
    {
        await using var stream = new MemoryStream(bytes);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        await Assert.That(async () =>
        {
            await foreach (var row in snapshot.ReadWithoutRowIdAsync("events", CancellationToken.None))
            {
                _ = row;
            }
        }).Throws<InvalidDataException>();
    }
}
