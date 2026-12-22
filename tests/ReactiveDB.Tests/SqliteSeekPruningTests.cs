// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Checks that index seeks skip unrelated subtrees.</summary>
public sealed class SqliteSeekPruningTests
{
    /// <summary>Fixture page size in bytes.</summary>
    private const int PageSize = 512;

    /// <summary>Index root page number.</summary>
    private const int RootPage = 9;

    /// <summary>Interior page header length and offset of its first cell pointer.</summary>
    private const int InteriorHeaderSize = 12;

    /// <summary>SQLite interior index page type.</summary>
    private const byte InteriorIndexPageType = 2;

    /// <summary>Invalid page type used to mark the unrelated subtree.</summary>
    private const byte InvalidPageType = 0;

    /// <summary>Prefix selected from a different subtree.</summary>
    private const long SelectedKey = 11L;

    /// <summary>Number of rows matching the selected prefix.</summary>
    private const int ExpectedRowCount = 10;

    /// <summary>Full traversal detects a damaged left subtree while a seek skips it.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task SeekSkipsUnrelatedCorruptSubtree()
    {
        var bytes = SqliteSeekFixture.Data();
        const int RootOffset = (RootPage - 1) * PageSize;
        await Assert.That(bytes[RootOffset]).IsEqualTo(InteriorIndexPageType);
        var cellOffset = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(RootOffset + InteriorHeaderSize, sizeof(ushort)));
        var leftChild = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(RootOffset + cellOffset, sizeof(uint)));
        bytes[checked(((int)leftChild - 1) * PageSize)] = InvalidPageType;

        await using var stream = new MemoryStream(bytes);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        await Assert.That(async () =>
        {
            await foreach (var row in snapshot.ReadIndexRangeAsync("ix_mix", [], [], CancellationToken.None))
            {
                _ = row;
            }
        }).Throws<InvalidDataException>();

        var rows = new List<IReadOnlyList<object?>>();
        await foreach (var row in snapshot.SeekIndexAsync("ix_mix", [SelectedKey], CancellationToken.None))
        {
            rows.Add(row);
        }

        await Assert.That(rows.Count).IsEqualTo(ExpectedRowCount);
        foreach (var row in rows)
        {
            await Assert.That(row[0]).IsEqualTo(SelectedKey);
        }
    }
}
