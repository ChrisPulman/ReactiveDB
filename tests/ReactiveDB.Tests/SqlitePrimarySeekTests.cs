// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Checks physical prefix and range seeks on a WITHOUT ROWID primary tree.</summary>
public sealed class SqlitePrimarySeekTests
{
    /// <summary>Fixture table with ascending sensor and descending tick.</summary>
    private const string Table = "events";

    /// <summary>Payload stored at tick one.</summary>
    private const string FirstPayload = "v1";

    /// <summary>Count of records per sensor.</summary>
    private const int Ticks = 150;

    /// <summary>Final sensor key.</summary>
    private const long LastSensor = 4;

    /// <summary>A full prefix spans interior records and caller changes cannot retarget the cursor.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DetachedPrefix()
    {
        await using var stream = new MemoryStream(SqliteIndexFixtures.Large());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        object?[] key = [LastSensor];
        var query = snapshot.SeekWithoutRowIdAsync(Table, key, CancellationToken.None);
        key[0] = 1L;
        var rows = await query.ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Ticks);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index][0]).IsEqualTo(LastSensor);
            await Assert.That(rows[index][1]).IsEqualTo((long)Ticks - index);
        }

        var point = await snapshot.SeekWithoutRowIdAsync(Table, [LastSensor, 1L], CancellationToken.None).SingleAsync();
        await Assert.That(point[^1]).IsEqualTo(FirstPayload);
        var absent = await snapshot.SeekWithoutRowIdAsync(Table, [LastSensor, 0L], CancellationToken.None).ToArrayAsync();
        await Assert.That(absent.Length).IsEqualTo(0);
    }

    /// <summary>Checks unequal endpoint widths and inclusive cross-sensor bounds in physical order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CrossSensorRange()
    {
        const long nextSensor = 2;
        const long firstTick = 3;
        await using var stream = new MemoryStream(SqliteIndexFixtures.Large());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        object?[] start = [1L, firstTick];
        object?[] end = [nextSensor];
        var pending = snapshot.ReadWithoutRowIdRangeAsync(Table, start, end, CancellationToken.None);
        start[1] = 1L;
        end[0] = LastSensor;
        var rows = await pending.ToArrayAsync();
        await Assert.That(rows.LongLength).IsEqualTo(firstTick + Ticks);
        await Assert.That(rows[0][1]).IsEqualTo(firstTick);
        await Assert.That(rows[firstTick][1]).IsEqualTo((long)Ticks);
        await Assert.That(rows[^1][0]).IsEqualTo(nextSensor);
        await Assert.That(rows[^1][1]).IsEqualTo(1L);
        var head = await snapshot.ReadWithoutRowIdRangeAsync(Table, [], [1L], CancellationToken.None).ToArrayAsync();
        var tail = await snapshot.ReadWithoutRowIdRangeAsync(Table, [LastSensor], [], CancellationToken.None).ToArrayAsync();
        await Assert.That(head.Length).IsEqualTo(Ticks);
        await Assert.That(tail.Length).IsEqualTo(Ticks);
    }

    /// <summary>Rejects rowid tables and invalid bounds while retaining cancellation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidInputs()
    {
        await using var stream = new MemoryStream(SqliteIndexFixtures.Small());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        await Assert.That(() => snapshot.SeekWithoutRowIdAsync(Table, [], CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(async () => await snapshot.SeekWithoutRowIdAsync(Table, [1L], new(true)).ToArrayAsync()).Throws<OperationCanceledException>();
        await Assert.That(async () => await snapshot.ReadWithoutRowIdRangeAsync(Table, [1L, 0L], [1L, 1L], CancellationToken.None).ToArrayAsync())
            .Throws<ArgumentException>();
        await Assert.That(async () => await snapshot.SeekWithoutRowIdAsync(Table, [1L, 1L, 1L], CancellationToken.None).ToArrayAsync())
            .Throws<ArgumentException>();
        await using var other = new MemoryStream(SqliteSkippedIndexTests.Fixture());
        await using var ordinary = await SqliteSnapshot.OpenAsync(other, true, CancellationToken.None);
        await Assert.That(async () => await ordinary.SeekWithoutRowIdAsync("automatic", ["one"], CancellationToken.None).ToArrayAsync())
            .Throws<NotSupportedException>();
    }

    /// <summary>Damaging the leftmost subtree affects a scan but leaves a far-right seek readable.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SkipsEarlierPages()
    {
        const int pageSize = 512;
        const int firstPointer = 12;
        var bytes = SqliteIndexFixtures.Large();
        var cell = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(pageSize + firstPointer));
        var left = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(pageSize + cell));
        bytes[checked(((int)left - 1) * pageSize)] = 0;
        await using var stream = new MemoryStream(bytes);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        await Assert.That(async () => await snapshot.ReadWithoutRowIdAsync(Table, CancellationToken.None).ToArrayAsync()).Throws<InvalidDataException>();
        var point = await snapshot.SeekWithoutRowIdAsync(Table, [LastSensor, 1L], CancellationToken.None).SingleAsync();
        await Assert.That(point[^1]).IsEqualTo(FirstPayload);
        var named = await snapshot.SeekNamedWithoutRowIdAsync(Table, [LastSensor, 1L], CancellationToken.None).SingleAsync();
        await Assert.That(named["VALUE"]).IsEqualTo(FirstPayload);
    }
}
