// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks rejection of unsupported and ambiguous SQLite index metadata.</summary>
public sealed class SqliteSeekUnsupportedTests
{
    /// <summary>Catalog type identifying an index.</summary>
    private const string IndexType = "index";

    /// <summary>Name used for duplicate index catalog records.</summary>
    private const string DuplicateIndex = "duplicate";

    /// <summary>Expression and automatic indexes cannot be sought as ordinary column indexes.</summary>
    /// <param name="index">The unsupported index to seek.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("idx_expression")]
    [Arguments("sqlite_autoindex_automatic_1")]
    public async Task UnsupportedIndexIsRejected(string index)
    {
        await using var stream = new MemoryStream(SqliteSkippedIndexTests.Fixture());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);

        await Assert.That(async () => await snapshot.SeekIndexAsync(index, [1L], CancellationToken.None).ToArrayAsync())
            .Throws<NotSupportedException>();
    }

    /// <summary>Duplicate index names are rejected even when their casing differs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DuplicateIndexMetadataIsRejected()
    {
        await using var stream = new MemoryStream(SqliteImportCatalogTests.Catalog(
            (IndexType, DuplicateIndex, true),
            (IndexType, "DUPLICATE", true)));
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);

        await Assert.That(async () => await snapshot.SeekIndexAsync(DuplicateIndex, [1L], CancellationToken.None).ToArrayAsync())
            .Throws<InvalidDataException>();
    }
}
