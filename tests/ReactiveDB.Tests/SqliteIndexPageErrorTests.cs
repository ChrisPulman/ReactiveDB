// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Rejects malformed leaf pages belonging to WITHOUT ROWID tables.</summary>
public sealed class SqliteIndexPageErrorTests
{
    /// <summary>SQLite page length and root page offset for the small fixture.</summary>
    private const int PageSize = 512;

    /// <summary>Leaf header fields and cell pointer slots.</summary>
    private const int CellCountOffset = 3;

    /// <summary>SQLite corruption fixture boundary.</summary>
    private const int ContentOffset = 5;

    /// <summary>SQLite corruption fixture boundary.</summary>
    private const int FirstPointerOffset = 8;

    /// <summary>SQLite corruption fixture boundary.</summary>
    private const int SecondPointerOffset = 10;

    /// <summary>Invalid page marker and varint bytes encoding a payload above the size limit.</summary>
    private const byte InvalidPageType = 255;

    /// <summary>SQLite corruption fixture boundary.</summary>
    private const byte OversizedPrefix = 0xA0;

    /// <summary>SQLite corruption fixture boundary.</summary>
    private const byte Continuation = 0x80;

    /// <summary>Remaining positions within the four-byte payload varint.</summary>
    private const int ThirdByte = 2;

    /// <summary>SQLite corruption fixture boundary.</summary>
    private const int FourthByte = 3;

    /// <summary>Rejects malformed headers, cell locations, and payload boundaries.</summary>
    /// <param name="damage">The corruption applied to the root leaf page.</param>
    /// <returns>A task representing the rejection assertion.</returns>
    [Test]
    [Arguments("type")]
    [Arguments("count")]
    [Arguments("content")]
    [Arguments("pointer-header")]
    [Arguments("pointer-end")]
    [Arguments("duplicate")]
    [Arguments("overlap")]
    [Arguments("oversized")]
    [Arguments("truncated")]
    public async Task RejectsMalformedLeaf(string damage)
    {
        var bytes = SqliteIndexFixtures.Small();
        Corrupt(bytes, damage);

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

    /// <summary>Applies malformed leaf metadata and payloads.</summary>
    /// <param name="bytes">The fixture bytes.</param>
    /// <param name="damage">The corruption selector.</param>
    private static void Corrupt(byte[] bytes, string damage)
    {
        var page = bytes.AsSpan(PageSize, PageSize);
        var first = BinaryPrimitives.ReadUInt16BigEndian(page[FirstPointerOffset..]);
        switch (damage)
        {
            case "type":
            {
                page[0] = InvalidPageType;
                break;
            }

            case "count":
            {
                BinaryPrimitives.WriteUInt16BigEndian(page[CellCountOffset..], ushort.MaxValue);
                break;
            }

            case "content":
            {
                BinaryPrimitives.WriteUInt16BigEndian(page[ContentOffset..], 1);
                break;
            }

            case "pointer-header":
            {
                BinaryPrimitives.WriteUInt16BigEndian(page[FirstPointerOffset..], FirstPointerOffset);
                break;
            }

            case "pointer-end":
            {
                BinaryPrimitives.WriteUInt16BigEndian(page[FirstPointerOffset..], PageSize);
                break;
            }

            case "duplicate":
            {
                BinaryPrimitives.WriteUInt16BigEndian(page[SecondPointerOffset..], first);
                break;
            }

            case "overlap":
            {
                BinaryPrimitives.WriteUInt16BigEndian(page[SecondPointerOffset..], (ushort)(first + 1));
                break;
            }

            default:
            {
                CorruptPayload(page, first, damage);
                break;
            }
        }
    }

    /// <summary>Applies invalid payload lengths.</summary>
    /// <param name="page">The leaf page.</param>
    /// <param name="first">The first cell offset.</param>
    /// <param name="damage">The corruption selector.</param>
    private static void CorruptPayload(Span<byte> page, int first, string damage)
    {
        switch (damage)
        {
            case "oversized":
            {
                page[first] = OversizedPrefix;
                page[first + 1] = Continuation;
                page[first + ThirdByte] = Continuation;
                page[first + FourthByte] = 0x01;
                break;
            }

            case "truncated":
            {
                BinaryPrimitives.WriteUInt16BigEndian(page[FirstPointerOffset..], PageSize - 1);
                page[PageSize - 1] = Continuation;
                break;
            }
        }
    }
}
