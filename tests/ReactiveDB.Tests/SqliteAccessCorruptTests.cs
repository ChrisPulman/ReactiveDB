// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Rejects malformed cells encountered by direct row lookup.</summary>
public sealed class SqliteAccessCorruptTests
{
    /// <summary>The reference fixture page size.</summary>
    private const int PageSize = 512;

    /// <summary>The first cell pointer in a table interior page.</summary>
    private const int InteriorPointer = 12;

    /// <summary>The first cell pointer in a table leaf page.</summary>
    private const int LeafPointer = 8;

    /// <summary>The offset of the fixture's first table leaf.</summary>
    private const int LeafOffset = PageSize * 5;

    /// <summary>The width of the interior child page number.</summary>
    private const int ChildBytes = 4;

    /// <summary>A varint byte requiring another byte.</summary>
    private const byte Continuation = 0x80;

    /// <summary>Rejects a truncated separator, invalid payload offset, or truncated payload varint.</summary>
    /// <param name="damage">The cell corruption to apply.</param>
    /// <returns>The asynchronous assertion.</returns>
    [Test]
    [Arguments("separator")]
    [Arguments("offset")]
    [Arguments("payload")]
    public async Task RejectsMalformedProbedCell(string damage)
    {
        var bytes = SqliteFixtureData.Utf8();
        if (damage == "separator")
        {
            BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(PageSize + InteriorPointer), PageSize - ChildBytes - 1);
            bytes[(PageSize + PageSize) - 1] = Continuation;
        }
        else
        {
            BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(LeafOffset + LeafPointer), (ushort)(damage == "offset" ? PageSize : PageSize - 1));
            bytes[LeafOffset + PageSize - 1] = Continuation;
        }

        await using var stream = new MemoryStream(bytes);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        await Assert.That(async () =>
        {
            _ = await snapshot.ReadRowAsync("sample", 1L, CancellationToken.None);
        }).Throws<InvalidDataException>();
    }
}
