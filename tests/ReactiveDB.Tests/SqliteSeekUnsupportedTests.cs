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

    /// <summary>Automatic index created by the fixture's unique constraint.</summary>
    private const string AutomaticIndex = "sqlite_autoindex_automatic_1";

    /// <summary>Second fixture row identifier and record count.</summary>
    private const int Second = 2;

    /// <summary>First stored text key.</summary>
    private const string FirstValue = "one";

    /// <summary>Second stored text key.</summary>
    private const string SecondValue = "two";

    /// <summary>Reads expression keys and follows their rowids to the source column.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExpressionIndexSeekAndRange()
    {
        const string index = "idx_expression";
        await using var stream = new MemoryStream(SqliteSkippedIndexTests.Fixture());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var first = await snapshot.SeekIndexAsync(index, [FirstValue], CancellationToken.None).SingleAsync();
        await Assert.That(first[0]).IsEqualTo(FirstValue);
        await Assert.That(first[1]).IsEqualTo(1L);
        var rows = await snapshot.ReadNamedIndexRangeAsync(index, [FirstValue], [SecondValue], CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Second);
        await Assert.That(rows[0]["value"]).IsEqualTo(FirstValue);
        await Assert.That(rows[1]["value"]).IsEqualTo(SecondValue);
        var missing = await snapshot.SeekNamedIndexAsync(index, ["ONE"], CancellationToken.None).ToArrayAsync();
        await Assert.That(missing.Length).IsEqualTo(0);
    }

    /// <summary>Seeks and ranges use the automatic unique index's actual ordered records.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AutomaticIndexSupportsSeekAndRangeAsync()
    {
        await using var stream = new MemoryStream(SqliteSkippedIndexTests.Fixture());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);

        var one = await snapshot.SeekIndexAsync(AutomaticIndex, [FirstValue], CancellationToken.None).ToArrayAsync();
        var absent = await snapshot.SeekIndexAsync(AutomaticIndex, ["ONE"], CancellationToken.None).ToArrayAsync();
        var both = await snapshot.ReadIndexRangeAsync(
            AutomaticIndex,
            [FirstValue],
            [SecondValue],
            CancellationToken.None)
            .ToArrayAsync();
        var upper = await snapshot.ReadIndexRangeAsync(
            AutomaticIndex,
            [SecondValue],
            [SecondValue],
            CancellationToken.None)
            .ToArrayAsync();

        await Assert.That(one.Length).IsEqualTo(1);
        await Assert.That(one[0][0]).IsEqualTo(FirstValue);
        await Assert.That(one[0][1]).IsEqualTo(1L);
        await Assert.That(absent.Length).IsEqualTo(0);
        await Assert.That(both.Length).IsEqualTo(Second);
        await Assert.That(both[0][0]).IsEqualTo(FirstValue);
        await Assert.That(both[0][1]).IsEqualTo(1L);
        await Assert.That(both[1][0]).IsEqualTo(SecondValue);
        await Assert.That(both[1][1]).IsEqualTo((long)Second);
        await Assert.That(upper.Length).IsEqualTo(1);
        await Assert.That(upper[0][0]).IsEqualTo(SecondValue);
        await Assert.That(upper[0][1]).IsEqualTo((long)Second);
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

        await Assert.That(async () => await snapshot.SeekIndexAsync(DuplicateIndex, [1L], CancellationToken.None)
            .ToArrayAsync())
            .Throws<InvalidDataException>();
    }
}
