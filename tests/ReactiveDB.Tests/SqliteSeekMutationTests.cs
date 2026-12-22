// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that deferred index reads retain the bounds supplied at invocation.</summary>
public sealed class SqliteSeekMutationTests
{
    /// <summary>Number of records for each integer key.</summary>
    private const int RecordsPerKey = 10;

    /// <summary>Number of integer keys in the selected range.</summary>
    private const int SelectedKeyCount = 3;

    /// <summary>Number of blob records in the selected range.</summary>
    private const int SelectedBlobCount = 2;

    /// <summary>First blob row identifier.</summary>
    private const long FirstBlobId = 10L;

    /// <summary>Second blob row identifier.</summary>
    private const long SecondBlobId = 11L;

    /// <summary>Seek retains the original key when the caller replaces an array element.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task SeekCopiesKeyArray()
    {
        await using var database = new MemoryStream(SqliteSeekFixture.Data());
        await using var snapshot = await SqliteSnapshot.OpenAsync(database, false, CancellationToken.None);
        object?[] key = [1L];
        var source = snapshot.SeekIndexAsync("ix_mix", key, CancellationToken.None);
        key[0] = -1L;
        var rows = await Collect(source);
        await Assert.That(rows.Count).IsEqualTo(RecordsPerKey);
        foreach (var row in rows)
        {
            await Assert.That(row[0]).IsEqualTo((object)1L);
        }
    }

    /// <summary>Range reads retain both original bounds when their arrays are changed.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task RangeCopiesBoundArrays()
    {
        await using var database = new MemoryStream(SqliteSeekFixture.Data());
        await using var snapshot = await SqliteSnapshot.OpenAsync(database, false, CancellationToken.None);
        object?[] lower = [-1L];
        object?[] upper = [1L];
        var source = snapshot.ReadIndexRangeAsync("ix_mix", lower, upper, CancellationToken.None);
        lower[0] = 1L;
        upper[0] = -1L;
        var rows = await Collect(source);
        await Assert.That(rows.Count).IsEqualTo(RecordsPerKey * SelectedKeyCount);
        var negativeCount = 0;
        var zeroCount = 0;
        var positiveCount = 0;
        foreach (var row in rows)
        {
            switch ((long)row[0]!)
            {
                case -1L:
                {
                    negativeCount++;
                    break;
                }

                case 0L:
                {
                    zeroCount++;
                    break;
                }

                case 1L:
                {
                    positiveCount++;
                    break;
                }
            }
        }

        await Assert.That(negativeCount).IsEqualTo(RecordsPerKey);
        await Assert.That(zeroCount).IsEqualTo(RecordsPerKey);
        await Assert.That(positiveCount).IsEqualTo(RecordsPerKey);
    }

    /// <summary>Seek copies the bytes of a blob key before enumeration begins.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task SeekCopiesBlobKey()
    {
        await using var database = new MemoryStream(SqliteSeekFixture.Values());
        await using var snapshot = await SqliteSnapshot.OpenAsync(database, false, CancellationToken.None);
        byte[] blob = [1];
        object?[] key = [blob];
        var source = snapshot.SeekIndexAsync("ix_types", key, CancellationToken.None);
        blob[0] = byte.MaxValue;
        var rows = await Collect(source);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0][1]).IsEqualTo((object)FirstBlobId);
    }

    /// <summary>Range reads copy bytes from both blob bounds before enumeration begins.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task RangeCopiesBlobBounds()
    {
        await using var database = new MemoryStream(SqliteSeekFixture.Values());
        await using var snapshot = await SqliteSnapshot.OpenAsync(database, false, CancellationToken.None);
        byte[] first = [1];
        byte[] second = [1, 0];
        object?[] lower = [first];
        object?[] upper = [second];
        var source = snapshot.ReadIndexRangeAsync("ix_types", lower, upper, CancellationToken.None);
        first[0] = byte.MaxValue;
        second[0] = byte.MaxValue;
        var rows = await Collect(source);
        await Assert.That(rows.Count).IsEqualTo(SelectedBlobCount);
        await Assert.That(rows[0][1]).IsEqualTo((object)FirstBlobId);
        await Assert.That(rows[1][1]).IsEqualTo((object)SecondBlobId);
    }

    /// <summary>Materializes physical index records.</summary>
    /// <param name="source">Records to collect.</param>
    /// <returns>The collected records.</returns>
    private static async Task<List<IReadOnlyList<object?>>> Collect(IAsyncEnumerable<IReadOnlyList<object?>> source)
    {
        var rows = new List<IReadOnlyList<object?>>();
        await foreach (var row in source)
        {
            rows.Add(row);
        }

        return rows;
    }
}
