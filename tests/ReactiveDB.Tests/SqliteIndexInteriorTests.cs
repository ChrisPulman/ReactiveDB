// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks traversal of a multi-page SQLite WITHOUT ROWID index.</summary>
public sealed class SqliteIndexInteriorTests
{
    /// <summary>Source table in the immutable fixture.</summary>
    private const string TableName = "events";

    /// <summary>Number of sensors in the reference database.</summary>
    private const int SensorCount = 4;

    /// <summary>Number of ticks for each sensor.</summary>
    private const int TicksPerSensor = 150;

    /// <summary>Index of the value column and the cursor interleaving stride.</summary>
    private const int IndexTwo = 2;

    /// <summary>Number of values in each physical record.</summary>
    private const int ColumnCount = 3;

    /// <summary>Disposes a cursor on an interior key using distinct operation and enumeration tokens.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StopsAtInteriorKey()
    {
        const int pageSize = 512;
        const int firstPointer = 12;
        const int cellCount = 3;
        const byte interior = 2;
        var bytes = SqliteIndexFixtures.Large();
        var offset = pageSize;
        while (bytes[offset] == interior)
        {
            var cell = System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(offset + firstPointer));
            var child = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(offset + cell));
            offset = (child - 1) * pageSize;
        }

        var leafCount = System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(offset + cellCount));
        await using var stream = new MemoryStream(bytes);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        using var operation = new CancellationTokenSource();
        using var enumeration = new CancellationTokenSource();
        var source = snapshot.ReadWithoutRowIdAsync(TableName, operation.Token);
        await using (var cursor = source.GetAsyncEnumerator(enumeration.Token))
        {
            for (var i = 0; i <= leafCount; i++)
            {
                await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            }

            await AssertRow(cursor.Current, leafCount);
        }

        await enumeration.CancelAsync();
        var records = await source.ToArrayAsync(CancellationToken.None);
        await Assert.That(records.Length).IsEqualTo(SensorCount * TicksPerSensor);
    }

    /// <summary>Checks every record, including records stored on interior pages, in index order.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ReadsAllInteriorAndLeafRecordsInOrder()
    {
        await using var stream = new MemoryStream(SqliteIndexFixtures.Large());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var index = 0;
        await foreach (var row in snapshot.ReadWithoutRowIdAsync(TableName, CancellationToken.None))
        {
            await AssertRow(row, index);
            index++;
        }

        await Assert.That(index).IsEqualTo(SensorCount * TicksPerSensor);
    }

    /// <summary>Checks that two cursors sharing a stream retain independent positions.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task InterleavedCursorsAreIndependent()
    {
        await using var stream = new MemoryStream(SqliteIndexFixtures.Large());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var rows = snapshot.ReadWithoutRowIdAsync(TableName, CancellationToken.None);
        await using var first = rows.GetAsyncEnumerator();
        await using var second = rows.GetAsyncEnumerator();
        const int total = SensorCount * TicksPerSensor;

        for (var index = 0; index < total; index++)
        {
            await Assert.That(await first.MoveNextAsync()).IsTrue();
            await AssertRow(first.Current, index);
            if (index % IndexTwo != 0)
            {
                continue;
            }

            await Assert.That(await second.MoveNextAsync()).IsTrue();
            await AssertRow(second.Current, index / IndexTwo);
        }

        await Assert.That(await first.MoveNextAsync()).IsFalse();
        for (var index = total / IndexTwo; index < total; index++)
        {
            await Assert.That(await second.MoveNextAsync()).IsTrue();
            await AssertRow(second.Current, index);
        }

        await Assert.That(await second.MoveNextAsync()).IsFalse();
    }

    /// <summary>Checks the physical values of a record at its expected index position.</summary>
    /// <param name="row">Physical record values.</param>
    /// <param name="index">Zero-based position in the index.</param>
    /// <returns>Completion.</returns>
    private static async Task AssertRow(IReadOnlyList<object?> row, int index)
    {
        var sensor = (long)((index / TicksPerSensor) + 1);
        var tick = (long)(TicksPerSensor - (index % TicksPerSensor));
        await Assert.That(row.Count).IsEqualTo(ColumnCount);
        await Assert.That(row[0]).IsEqualTo(sensor);
        await Assert.That(row[1]).IsEqualTo(tick);
        await Assert.That(row[IndexTwo]).IsEqualTo($"v{tick}");
    }
}
