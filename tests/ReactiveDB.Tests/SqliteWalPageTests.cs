// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Validates the effective database header supplied by committed WAL page one.</summary>
public sealed class SqliteWalPageTests
{
    /// <summary>Fixture page size in bytes.</summary>
    private const int PageBytes = 512;

    /// <summary>Width of a database header integer.</summary>
    private const int HeaderWordBytes = 4;

    /// <summary>Schema format field offset.</summary>
    private const int SchemaFormatOffset = 44;

    /// <summary>Text encoding field offset.</summary>
    private const int EncodingOffset = 56;

    /// <summary>Declared database page count offset.</summary>
    private const int PageCountOffset = 28;

    /// <summary>File change counter offset.</summary>
    private const int ChangeCounterOffset = 24;

    /// <summary>Version-valid-for field offset.</summary>
    private const int VersionValidOffset = 92;

    /// <summary>A committed header restores encoding and schema information absent from the base.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task CommittedPageOneControlsSchemaAndEncoding()
    {
        var bytes = SqliteWalBuilder.Base();
        var page = bytes[..PageBytes];
        bytes.AsSpan(SchemaFormatOffset, HeaderWordBytes).Clear();
        bytes.AsSpan(EncodingOffset, HeaderWordBytes).Clear();
        await using var database = new MemoryStream(bytes);
        await using var wal = new MemoryStream(SqliteWalBuilder.Build(PageBytes, false, (1U, (uint)(bytes.Length / PageBytes), page)));
        await using var snapshot = await SqliteSnapshot.OpenWalAsync(database, wal, true, CancellationToken.None);
        var foundSample = false;
        await foreach (var entry in snapshot.ReadSchemaAsync(CancellationToken.None))
        {
            foundSample |= string.Equals(entry.Name, "sample", StringComparison.Ordinal);
        }

        await Assert.That(foundSample).IsTrue();
    }

    /// <summary>Effective headers cannot introduce unsupported physical layouts or invalid encoding.</summary>
    /// <param name="offset">Header byte to replace.</param>
    /// <param name="value">Replacement byte.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments(59, (byte)4)]
    [Arguments(16, (byte)4)]
    [Arguments(20, (byte)1)]
    public async Task InvalidEffectiveHeaderIsRejected(int offset, byte value)
    {
        var bytes = SqliteWalBuilder.Base();
        var page = bytes[..PageBytes];
        page[offset] = value;
        await using var database = new MemoryStream(bytes);
        await using var wal = new MemoryStream(SqliteWalBuilder.Build(PageBytes, false, (1U, (uint)(bytes.Length / PageBytes), page)));
        await Assert.That(async () => await SqliteSnapshot.OpenWalAsync(database, wal, true, CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Committed growth uses the logical size when checking page one's declared length.</summary>
    /// <param name="valid">Whether the header declares the committed logical size.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task GrowthValidatesEffectiveDeclaredSize(bool valid)
    {
        var bytes = SqliteWalBuilder.Base();
        var page = bytes[..PageBytes];
        var count = (uint)(bytes.Length / PageBytes) + 1U;
        BinaryPrimitives.WriteUInt32BigEndian(page.AsSpan(PageCountOffset, HeaderWordBytes), valid ? count : count + 1U);
        page.AsSpan(ChangeCounterOffset, HeaderWordBytes).CopyTo(page.AsSpan(VersionValidOffset, HeaderWordBytes));
        await using var database = new MemoryStream(bytes);
        await using var wal = new MemoryStream(SqliteWalBuilder.Build(PageBytes, false, (1U, 0U, page), (count, count, new byte[PageBytes])));
        if (!valid)
        {
            await Assert.That(async () => await SqliteSnapshot.OpenWalAsync(database, wal, true, CancellationToken.None)).Throws<InvalidDataException>();
            return;
        }

        await using var snapshot = await SqliteSnapshot.OpenWalAsync(database, wal, true, CancellationToken.None);
        await Assert.That(snapshot.PageCount).IsEqualTo(count);
    }

    /// <summary>Applies a complete transaction that allocates overflow pages for a WITHOUT ROWID table.</summary>
    /// <param name="complete">Whether the last frame is intact.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task IndexOverflowGrowth(bool complete)
    {
        const byte walVersion = 2;
        const int textColumn = 2;
        const int textLength = 2_000;
        var original = SqliteIndexFixtures.Empty();
        var expanded = SqliteIndexFixtures.Overflow();
        original[18] = walVersion;
        original[19] = walVersion;
        expanded[18] = walVersion;
        expanded[19] = walVersion;
        var frames = new (uint Page, uint Size, byte[] Data)[expanded.Length / PageBytes];
        for (var i = 0; i < frames.Length; i++)
        {
            var page = (uint)i + 1;
            frames[i] = (page, page == frames.Length ? page : 0U, expanded.AsSpan(i * PageBytes, PageBytes).ToArray());
        }

        var bytes = SqliteWalBuilder.Build(PageBytes, true, frames);
        await using var database = new MemoryStream(original);
        await using var wal = new MemoryStream(bytes, 0, complete ? bytes.Length : bytes.Length - 1, false);
        await using var snapshot = await SqliteSnapshot.OpenWalAsync(database, wal, true, CancellationToken.None);
        var rows = await snapshot.ReadWithoutRowIdAsync("events", CancellationToken.None).ToArrayAsync();
        await Assert.That(snapshot.PageCount).IsEqualTo((uint)(complete ? frames.Length : original.Length / PageBytes));
        await Assert.That(rows.Length).IsEqualTo(complete ? 1 : 0);
        if (complete)
        {
            await Assert.That(rows[0][textColumn]).IsEqualTo(new string('x', textLength));
        }
    }
}
