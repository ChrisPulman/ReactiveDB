// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks validation of snapshot index seek and range arguments.</summary>
public sealed class SqliteSeekValidationTests
{
    /// <summary>Index over the category column in the imported-index fixture.</summary>
    private const string IndexName = "ix_category";

    /// <summary>Rejects null or empty point keys.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SeekRejectsNullAndEmptyKeys()
    {
        await using var stream = SqliteImportedIndexTests.Fixture();
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);

        await Assert.That(async () => await ConsumeAsync(snapshot.SeekIndexAsync(IndexName, null!, CancellationToken.None))).Throws<ArgumentNullException>();
        await Assert.That(async () => await ConsumeAsync(snapshot.SeekIndexAsync(IndexName, [], CancellationToken.None))).Throws<ArgumentException>();
    }

    /// <summary>Rejects null range endpoints while allowing empty endpoints.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RangeRejectsNullEndpointsAndAcceptsEmptyEndpoints()
    {
        await using var stream = SqliteImportedIndexTests.Fixture();
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);

        await Assert.That(async () => await ConsumeAsync(snapshot.ReadIndexRangeAsync(IndexName, null!, [], CancellationToken.None))).Throws<ArgumentNullException>();
        await Assert.That(async () => await ConsumeAsync(snapshot.ReadIndexRangeAsync(IndexName, [], null!, CancellationToken.None))).Throws<ArgumentNullException>();
        const int expectedRows = 3;
        await Assert.That(await CountAsync(snapshot.ReadIndexRangeAsync(IndexName, [], [], CancellationToken.None))).IsEqualTo(expectedRows);
    }

    /// <summary>Rejects empty and whitespace index names for both operations.</summary>
    /// <param name="name">Invalid index name.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("")]
    [Arguments("  ")]
    public async Task InvalidIndexNamesAreRejected(string name)
    {
        await using var stream = SqliteImportedIndexTests.Fixture();
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);

        await Assert.That(async () => await ConsumeAsync(snapshot.SeekIndexAsync(name, ["same"], CancellationToken.None))).Throws<ArgumentException>();
        await Assert.That(async () => await ConsumeAsync(snapshot.ReadIndexRangeAsync(name, [], [], CancellationToken.None))).Throws<ArgumentException>();
    }

    /// <summary>Rejects null index names for both operations.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NullIndexNamesAreRejected()
    {
        await using var stream = SqliteImportedIndexTests.Fixture();
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);

        await Assert.That(async () => await ConsumeAsync(snapshot.SeekIndexAsync(null!, ["same"], CancellationToken.None))).Throws<ArgumentNullException>();
        await Assert.That(async () => await ConsumeAsync(snapshot.ReadIndexRangeAsync(null!, [], [], CancellationToken.None))).Throws<ArgumentNullException>();
    }

    /// <summary>Rejects unsupported key values in a point key or either range endpoint.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task UnsupportedKeyValuesAreRejected()
    {
        await using var stream = SqliteImportedIndexTests.Fixture();
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);

        foreach (var value in new object[] { DateTime.UnixEpoch, double.NaN })
        {
            await Assert.That(async () => await ConsumeAsync(snapshot.SeekIndexAsync(IndexName, [value], CancellationToken.None))).Throws<ArgumentException>();
            await Assert.That(async () => await ConsumeAsync(snapshot.ReadIndexRangeAsync(IndexName, [value], [], CancellationToken.None))).Throws<ArgumentException>();
            await Assert.That(async () => await ConsumeAsync(snapshot.ReadIndexRangeAsync(IndexName, [], [value], CancellationToken.None))).Throws<ArgumentException>();
        }
    }

    /// <summary>Rejects unknown indexes, keys wider than the index, and reversed bounds during enumeration.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task InvalidResolvedIndexAndBoundsAreRejected()
    {
        await using var stream = SqliteImportedIndexTests.Fixture();
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);

        const string Extra = "extra";
        var missingPoint = snapshot.SeekIndexAsync("missing_index", ["same"], CancellationToken.None);
        var missingRange = snapshot.ReadIndexRangeAsync("missing_index", [], [], CancellationToken.None);
        var widePoint = snapshot.SeekIndexAsync(IndexName, ["same", Extra], CancellationToken.None);
        var wideLower = snapshot.ReadIndexRangeAsync(IndexName, ["same", Extra], [], CancellationToken.None);
        var wideUpper = snapshot.ReadIndexRangeAsync(IndexName, [], ["same", Extra], CancellationToken.None);
        var reversed = snapshot.ReadIndexRangeAsync(IndexName, ["z"], ["a"], CancellationToken.None);

        await Assert.That(async () => await ConsumeAsync(missingPoint)).Throws<ArgumentException>();
        await Assert.That(async () => await ConsumeAsync(missingRange)).Throws<ArgumentException>();
        await Assert.That(async () => await ConsumeAsync(widePoint)).Throws<ArgumentException>();
        await Assert.That(async () => await ConsumeAsync(wideLower)).Throws<ArgumentException>();
        await Assert.That(async () => await ConsumeAsync(wideUpper)).Throws<ArgumentException>();
        await Assert.That(async () => await ConsumeAsync(reversed)).Throws<ArgumentException>();
    }

    /// <summary>Fully enumerates a sequence so deferred validation executes.</summary>
    /// <param name="rows">Index records.</param>
    /// <returns>A task representing enumeration.</returns>
    private static async Task ConsumeAsync(IAsyncEnumerable<IReadOnlyList<object?>> rows) => _ = await CountAsync(rows);

    /// <summary>Counts all index records.</summary>
    /// <param name="rows">Index records.</param>
    /// <returns>The number of records.</returns>
    private static async Task<int> CountAsync(IAsyncEnumerable<IReadOnlyList<object?>> rows)
    {
        var count = 0;
        await foreach (var _ in rows)
        {
            count++;
        }

        return count;
    }
}
