// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies SQLite index ordering across storage classes.</summary>
public sealed class SqliteSeekStorageTests
{
    /// <summary>Negative real fixture value.</summary>
    private const double NegativeReal = -2.5;

    /// <summary>Positive real fixture value.</summary>
    private const double PositiveReal = 1.5;

    /// <summary>Integer beyond exact double precision.</summary>
    private const long LargeInteger = 9_007_199_254_740_993L;

    /// <summary>Short blob fixture row.</summary>
    private const long ShortBlobRow = 10;

    /// <summary>Long blob fixture row.</summary>
    private const long LongBlobRow = 11;

    /// <summary>Final blob fixture row.</summary>
    private const long FinalBlobRow = 12;

    /// <summary>The index containing mixed SQLite storage classes.</summary>
    private const string IndexName = "ix_types";

    /// <summary>Text range lower bound.</summary>
    private static readonly object?[] TextLowerBound = ["A"];

    /// <summary>Numeric comparison accepts equivalent integer and real search keys.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task SeekComparesNumericValuesAcrossClrTypes()
    {
        await using var stream = new MemoryStream(SqliteSeekFixture.Values());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        foreach (var key in new object[] { 0L, 0.0, NegativeReal, PositiveReal, long.MinValue, LargeInteger, long.MaxValue })
        {
            var rows = new List<IReadOnlyList<object?>>();
            await foreach (var row in snapshot.SeekIndexAsync(IndexName, [key], CancellationToken.None))
            {
                rows.Add(row);
            }

            await Assert.That(rows.Count).IsEqualTo(1);
        }
    }

    /// <summary>Ranges preserve numeric, text, and blob storage class order.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task RangeSpansTextAndBlobStorageClassesInclusively()
    {
        await using var stream = new MemoryStream(SqliteSeekFixture.Values());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var ids = new List<long>();
        await foreach (var row in snapshot.ReadIndexRangeAsync(IndexName, TextLowerBound, [(byte[])[1, 0]], CancellationToken.None))
        {
            ids.Add((long)row[1]!);
        }

        await Assert.That(string.Join(",", ids)).IsEqualTo("8,9,10,11");
    }

    /// <summary>Null and blob keys match exact values, including blob prefix boundaries.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task SeekDistinguishesNullAndBlobPrefixes()
    {
        await using var stream = new MemoryStream(SqliteSeekFixture.Values());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        foreach (var (key, expected) in new (object? Key, long Id)[] { (null, 1), ((byte[])[1], ShortBlobRow), ((byte[])[1, 0], LongBlobRow), (new byte[] { byte.MaxValue }, FinalBlobRow) })
        {
            var ids = new List<long>();
            await foreach (var row in snapshot.SeekIndexAsync(IndexName, [key], CancellationToken.None))
            {
                ids.Add((long)row[1]!);
            }

            await Assert.That(ids.Count).IsEqualTo(1);
            await Assert.That(ids[0]).IsEqualTo(expected);
        }
    }
}
