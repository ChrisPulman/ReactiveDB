// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies generated columns on a WITHOUT ROWID snapshot table.</summary>
public sealed class SqliteGeneratedIndexTests
{
    /// <summary>Fixture relation name.</summary>
    private const string Table = "events";

    /// <summary>Source value column.</summary>
    private const string ValueColumn = "value";

    /// <summary>Virtual column.</summary>
    private const string TwiceColumn = "twice";

    /// <summary>First key column.</summary>
    private const string SensorColumn = "sensor";

    /// <summary>Second key column.</summary>
    private const string TickColumn = "tick";

    /// <summary>Stored generated column.</summary>
    private const string TotalColumn = "total";

    /// <summary>Number of declared columns.</summary>
    private const int DeclaredColumns = 5;

    /// <summary>Number of physical fields.</summary>
    private const int PhysicalColumns = 4;

    /// <summary>Number of records.</summary>
    private const int RowCount = 2;

    /// <summary>First source value.</summary>
    private const long FirstValue = 3;

    /// <summary>Second source value.</summary>
    private const long SecondValue = 4;

    /// <summary>First virtual value.</summary>
    private const long FirstTwice = 6;

    /// <summary>Second virtual value.</summary>
    private const long SecondTwice = 8;

    /// <summary>First stored generated value.</summary>
    private const long FirstTotal = 7;

    /// <summary>Second stored generated value.</summary>
    private const long SecondTotal = 10;

    /// <summary>Virtual columns have no physical slot and stored columns follow key fields.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DescriptionPreservesGeneratedMetadata()
    {
        await using var stream = new MemoryStream(SqliteGeneratedFixtures.Small());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, false, CancellationToken.None);
        var info = await snapshot.DescribeTableAsync(Table, CancellationToken.None);
        await Assert.That(info.WithoutRowId).IsTrue();
        await Assert.That(info.Columns.Count).IsEqualTo(DeclaredColumns);
        await Assert.That(info.Columns[0].Name).IsEqualTo(ValueColumn);
        await Assert.That(info.Columns[1].Name).IsEqualTo(TwiceColumn);
        await Assert.That(info.Columns[RowCount].Name).IsEqualTo(SensorColumn);
        await Assert.That(info.Columns[PhysicalColumns - 1].Name).IsEqualTo(TickColumn);
        await Assert.That(info.Columns[PhysicalColumns].Name).IsEqualTo(TotalColumn);
        var value = info.Columns[0];
        var twice = info.Columns[1];
        var total = info.Columns[PhysicalColumns];
        await Assert.That(value.StorageOrdinal).IsEqualTo(RowCount);
        await Assert.That(value.IsVirtual).IsFalse();
        await Assert.That(value.IsStored).IsFalse();
        await Assert.That(value.GeneratedSql).IsNull();
        await Assert.That(twice.IsVirtual).IsTrue();
        await Assert.That(twice.IsStored).IsFalse();
        await Assert.That(twice.StorageOrdinal).IsEqualTo(-1);
        await Assert.That(twice.GeneratedSql).IsEqualTo("value * 2");
        await Assert.That(total.IsVirtual).IsFalse();
        await Assert.That(total.IsStored).IsTrue();
        await Assert.That(total.StorageOrdinal).IsEqualTo(PhysicalColumns - 1);
        await Assert.That(total.GeneratedSql).IsEqualTo("twice + tick");
        await Assert.That(info.Columns[RowCount].StorageOrdinal).IsEqualTo(0);
        await Assert.That(info.Columns[PhysicalColumns - 1].StorageOrdinal).IsEqualTo(1);
    }

    /// <summary>Physical records contain key fields followed by stored non-key values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PhysicalScanOmitsVirtualField()
    {
        await using var stream = new MemoryStream(SqliteGeneratedFixtures.Small());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, false, CancellationToken.None);
        var rows = await snapshot.ReadWithoutRowIdAsync(Table, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0].Count).IsEqualTo(PhysicalColumns);
        await Assert.That(rows[1].Count).IsEqualTo(PhysicalColumns);
        await Assert.That(rows[0][0]).IsEqualTo((object)"a");
        await Assert.That(rows[0][1]).IsEqualTo((object)1L);
        await Assert.That(rows[0][RowCount]).IsEqualTo((object)FirstValue);
        await Assert.That(rows[0][PhysicalColumns - 1]).IsEqualTo((object)FirstTotal);
        await Assert.That(rows[1][0]).IsEqualTo((object)"b");
        await Assert.That(rows[1][1]).IsEqualTo((object)(long)RowCount);
        await Assert.That(rows[1][RowCount]).IsEqualTo((object)SecondValue);
        await Assert.That(rows[1][PhysicalColumns - 1]).IsEqualTo((object)SecondTotal);
    }

    /// <summary>Named and SQL reads return the virtual and stored values in declaration order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NamedAndSqlScansProjectGeneratedValues()
    {
        await using var stream = new MemoryStream(SqliteGeneratedFixtures.Small());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, false, CancellationToken.None);
        var named = await snapshot.ReadNamedRowsAsync(Table, CancellationToken.None).ToArrayAsync();
        var sql = await snapshot.QuerySqliteAsync("SELECT value, twice, sensor, tick, total FROM sqlite_scan('input','events') ORDER BY sensor", CancellationToken.None).ToArrayAsync();
        await CheckRowsAsync(named);
        await CheckRowsAsync(sql);
    }

    /// <summary>Key reads map each selected record back to declared columns and computed values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NamedPrimaryProjection()
    {
        await using var stream = new MemoryStream(SqliteGeneratedFixtures.Small());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, false, CancellationToken.None);
        object?[] prefix = ["a"];
        object?[] upper = ["b"];
        var pending = snapshot.SeekNamedWithoutRowIdAsync(Table, prefix, CancellationToken.None);
        var range = snapshot.ReadNamedWithoutRowIdRangeAsync(Table, prefix, upper, CancellationToken.None);
        prefix[0] = "b";
        upper[0] = "a";
        var row = await pending.SingleAsync();
        await Assert.That(row[TwiceColumn]).IsEqualTo(FirstTwice);
        await Assert.That(row[TotalColumn]).IsEqualTo(FirstTotal);
        await Assert.That(string.Join(",", row.Keys)).IsEqualTo("value,twice,sensor,tick,total");
        await CheckRowsAsync(await range.ToArrayAsync());
        var first = await snapshot.ReadNamedWithoutRowIdRangeAsync(Table, [], ["a"], CancellationToken.None).SingleAsync();
        await Assert.That(first[ValueColumn]).IsEqualTo(FirstValue);
        var missing = await snapshot.SeekNamedWithoutRowIdAsync(Table, ["absent"], CancellationToken.None).ToArrayAsync();
        await Assert.That(missing.Length).IsEqualTo(0);
    }

    /// <summary>Named seeks validate bounds and honor enumeration cancellation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NamedPrimaryBoundaries()
    {
        await using var stream = new MemoryStream(SqliteGeneratedFixtures.Small());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, false, CancellationToken.None);
        await Assert.That(() => snapshot.SeekNamedWithoutRowIdAsync(Table, [], CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(async () => await snapshot.ReadNamedWithoutRowIdRangeAsync(Table, ["b"], ["a"], CancellationToken.None).ToArrayAsync())
            .Throws<ArgumentException>();
        using var cancellation = new CancellationTokenSource();
        await using var cursor = snapshot.ReadNamedWithoutRowIdRangeAsync(Table, [], [], CancellationToken.None).GetAsyncEnumerator(cancellation.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await cancellation.CancelAsync();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Distinct caller and consumer tokens are linked for each enumeration and released on exit.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NamedPrimaryLinkedCancellation()
    {
        await using var stream = new MemoryStream(SqliteGeneratedFixtures.Small());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, false, CancellationToken.None);
        using var operation = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var rows = snapshot.ReadNamedWithoutRowIdRangeAsync(Table, [], [], operation.Token);
        await using (var early = rows.GetAsyncEnumerator(consumer.Token))
        {
            await Assert.That(await early.MoveNextAsync()).IsTrue();
            await Assert.That(early.Current[SensorColumn]).IsEqualTo("a");
        }

        await CheckRowsAsync(await rows.ToArrayAsync(consumer.Token));
        await using var interrupted = rows.GetAsyncEnumerator(consumer.Token);
        await Assert.That(await interrupted.MoveNextAsync()).IsTrue();
        await operation.CancelAsync();
        await Assert.That(async () => await interrupted.MoveNextAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Checks the declared values in both logical projection paths.</summary>
    /// <param name="rows">Projected rows.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckRowsAsync(IReadOnlyDictionary<string, object?>[] rows)
    {
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(string.Join(",", rows[0].Keys)).IsEqualTo("value,twice,sensor,tick,total");
        await Assert.That(rows[0][ValueColumn]).IsEqualTo((object)FirstValue);
        await Assert.That(rows[0][TwiceColumn]).IsEqualTo((object)FirstTwice);
        await Assert.That(rows[0][SensorColumn]).IsEqualTo((object)"a");
        await Assert.That(rows[0][TickColumn]).IsEqualTo((object)1L);
        await Assert.That(rows[0][TotalColumn]).IsEqualTo((object)FirstTotal);
        await Assert.That(rows[1][ValueColumn]).IsEqualTo((object)SecondValue);
        await Assert.That(rows[1][TwiceColumn]).IsEqualTo((object)SecondTwice);
        await Assert.That(rows[1][SensorColumn]).IsEqualTo((object)"b");
        await Assert.That(rows[1][TickColumn]).IsEqualTo((object)(long)RowCount);
        await Assert.That(rows[1][TotalColumn]).IsEqualTo((object)SecondTotal);
    }
}
