// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Rejects malformed WITHOUT ROWID interior tree topology.</summary>
public sealed class SqliteIndexTreeErrorTests
{
    /// <summary>Fixture page size and root byte offset.</summary>
    private const int PageSize = 512;

    /// <summary>Index root page number.</summary>
    private const uint RootPage = 2;

    /// <summary>Root rightmost child field offset.</summary>
    private const int RightChildOffset = 520;

    /// <summary>Root first cell pointer offset.</summary>
    private const int FirstPointerOffset = 524;

    /// <summary>Root cell count offset.</summary>
    private const int CellCountOffset = 515;

    /// <summary>Database header page count offset.</summary>
    private const int DatabasePageCountOffset = 28;

    /// <summary>Interior page header length.</summary>
    private const int InteriorHeaderSize = 12;

    /// <summary>Rejects a cycle through the first left child.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task RejectsLeftChildCycle()
    {
        var bytes = SqliteIndexFixtures.Large();
        SetLeftChild(bytes, PageSize, RootPage);
        await RejectAsync(bytes);
    }

    /// <summary>Rejects a cycle through the rightmost child.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task RejectsRightChildCycle()
    {
        var bytes = SqliteIndexFixtures.Large();
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(RightChildOffset, sizeof(uint)), RootPage);
        await RejectAsync(bytes);
    }

    /// <summary>Rejects a table page embedded in an index tree.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task RejectsMixedChildPageType()
    {
        var bytes = SqliteIndexFixtures.Large();
        var pointer = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(FirstPointerOffset, sizeof(ushort)));
        var child = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(PageSize + pointer, sizeof(uint)));

        // SQLite table leaf page type.
        const byte TableLeafType = 13;
        bytes[checked(((int)child - 1) * PageSize)] = TableLeafType;
        await RejectAsync(bytes);
    }

    /// <summary>Rejects the catalog page as an index child.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task RejectsPageOneChild()
    {
        var bytes = SqliteIndexFixtures.Large();
        SetLeftChild(bytes, PageSize, 1);
        await RejectAsync(bytes);
    }

    /// <summary>Rejects an interior page with no separator cells.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task RejectsEmptyInterior()
    {
        var bytes = SqliteIndexFixtures.Large();
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(CellCountOffset, sizeof(ushort)), 0);
        await RejectAsync(bytes);
    }

    /// <summary>Rejects a chain of distinct interior pages beyond the traversal limit.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task RejectsExcessiveDepth()
    {
        // Number of synthetic interior pages, exceeding the traversal limit.
        const int ChainLength = 66;
        var original = SqliteIndexFixtures.Large();
        var firstNewPage = (original.Length / PageSize) + 1;
        var bytes = new byte[original.Length + (ChainLength * PageSize)];
        original.CopyTo(bytes, 0);
        for (var index = 0; index < ChainLength; index++)
        {
            var page = firstNewPage + index;
            original.AsSpan(PageSize, PageSize).CopyTo(bytes.AsSpan((page - 1) * PageSize, PageSize));
            if (index < (ChainLength - 1))
            {
                SetLeftChild(bytes, (page - 1) * PageSize, checked((uint)(page + 1)));
            }
        }

        SetLeftChild(bytes, PageSize, checked((uint)firstNewPage));
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(DatabasePageCountOffset, sizeof(uint)), checked((uint)(bytes.Length / PageSize)));
        await RejectAsync(bytes);
    }

    /// <summary>Changes the child pointer in the first interior cell.</summary>
    /// <param name="bytes">Database bytes.</param>
    /// <param name="pageOffset">Interior page offset.</param>
    /// <param name="child">Replacement page number.</param>
    private static void SetLeftChild(byte[] bytes, int pageOffset, uint child)
    {
        var pointer = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(pageOffset + InteriorHeaderSize, sizeof(ushort)));
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(pageOffset + pointer, sizeof(uint)), child);
    }

    /// <summary>Enumerates the tree and verifies corruption is reported.</summary>
    /// <param name="bytes">Malformed database.</param>
    /// <returns>The asynchronous assertion.</returns>
    private static async Task RejectAsync(byte[] bytes)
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
