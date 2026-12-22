// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks index navigation with keys stored across overflow pages.</summary>
public sealed class SqliteSeekOverflowTests
{
    /// <summary>Wide text index.</summary>
    private const string IndexName = "ix_wide";

    /// <summary>Number of fixture rows.</summary>
    private const int RowCount = 60;

    /// <summary>Number of fields in each index entry.</summary>
    private const int FieldCount = 2;

    /// <summary>Length of the text suffix stored on overflow pages.</summary>
    private const int SuffixLength = 700;

    /// <summary>Every wide key remains searchable, including interior separators.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SeekReconstructsEveryOverflowKey()
    {
        await using var stream = new MemoryStream(SqliteSeekFixture.Wide());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, false, CancellationToken.None);
        for (var id = 1; id <= RowCount; id++)
        {
            var count = 0;
            await foreach (var row in snapshot.SeekIndexAsync(IndexName, [Key(id)], CancellationToken.None))
            {
                await Assert.That(row.Count).IsEqualTo(FieldCount);
                await Assert.That(row[0]).IsEqualTo(Key(id));
                await Assert.That(row[1]).IsEqualTo((long)id);
                count++;
            }

            await Assert.That(count).IsEqualTo(1);
        }
    }

    /// <summary>Inclusive ranges preserve complete payloads and index order.</summary>
    /// <param name="lower">First expected row.</param>
    /// <param name="upper">Last expected row.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1, 60)]
    [Arguments(9, 42)]
    [Arguments(30, 30)]
    [Arguments(58, 60)]
    public async Task RangeCrossesOverflowPages(int lower, int upper)
    {
        await using var stream = new MemoryStream(SqliteSeekFixture.Wide());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, false, CancellationToken.None);
        var expected = lower;
        await foreach (var row in snapshot.ReadIndexRangeAsync(IndexName, [Key(lower)], [Key(upper)], CancellationToken.None))
        {
            await Assert.That(row.Count).IsEqualTo(FieldCount);
            await Assert.That(row[0]).IsEqualTo(Key(expected));
            await Assert.That(row[1]).IsEqualTo((long)expected);
            expected++;
        }

        await Assert.That(expected).IsEqualTo(upper + 1);
    }

    /// <summary>Creates an independently expected complete fixture key.</summary>
    /// <param name="id">Fixture row identifier.</param>
    /// <returns>The full indexed text.</returns>
    private static string Key(int id) => id.ToString("D4", CultureInfo.InvariantCulture) + new string('x', SuffixLength);
}
