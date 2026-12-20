// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks physical records read from SQLite WITHOUT ROWID tables.</summary>
public sealed class SqliteIndexReadTests
{
    /// <summary>Number of physical columns in each record.</summary>
    private const int ColumnCount = 3;

    /// <summary>Length of the overflow text value.</summary>
    private const int OverflowTextLength = 2000;

    /// <summary>Second fixture key value.</summary>
    private const long SecondKey = 2L;

    /// <summary>Number of records in the small fixture.</summary>
    private const int SmallRowCount = 3;

    /// <summary>Checks primary key traversal order, physical columns, and case-insensitive lookup.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ReadsRowsInPrimaryKeyOrder()
    {
        await using var stream = new MemoryStream(SqliteIndexFixtures.Small());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var rows = await Collect(snapshot.ReadWithoutRowIdAsync("EVENTS", CancellationToken.None));

        await Assert.That(rows.Count).IsEqualTo(SmallRowCount);
        await Assert.That(rows[0].Count).IsEqualTo(ColumnCount);
        await Assert.That(rows[0][0]).IsEqualTo(1L);
        await Assert.That(rows[0][1]).IsEqualTo(SecondKey);
        await Assert.That(rows[0][2]).IsEqualTo("v2");
        await Assert.That(rows[1].Count).IsEqualTo(ColumnCount);
        await Assert.That(rows[1][0]).IsEqualTo(1L);
        await Assert.That(rows[1][1]).IsEqualTo(1L);
        await Assert.That(rows[1][2]).IsEqualTo("v1");
        await Assert.That(rows[2].Count).IsEqualTo(ColumnCount);
        await Assert.That(rows[2][0]).IsEqualTo(SecondKey);
        await Assert.That(rows[2][1]).IsEqualTo(1L);
        await Assert.That(rows[2][2]).IsEqualTo("v1");
    }

    /// <summary>Checks that an empty WITHOUT ROWID table yields no records.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ReadsEmptyTable()
    {
        await using var stream = new MemoryStream(SqliteIndexFixtures.Empty());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var rows = await Collect(snapshot.ReadWithoutRowIdAsync("events", CancellationToken.None));

        await Assert.That(rows.Count).IsEqualTo(0);
    }

    /// <summary>Checks a record whose text spans overflow pages.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ReadsOverflowRecord()
    {
        await using var stream = new MemoryStream(SqliteIndexFixtures.Overflow());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var rows = await Collect(snapshot.ReadWithoutRowIdAsync("events", CancellationToken.None));

        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0].Count).IsEqualTo(ColumnCount);
        await Assert.That(rows[0][0]).IsEqualTo(1L);
        await Assert.That(rows[0][1]).IsEqualTo(1L);
        await Assert.That(rows[0][2]).IsEqualTo(new string('x', OverflowTextLength));
    }

    /// <summary>Materializes records for ordered assertions.</summary>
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
