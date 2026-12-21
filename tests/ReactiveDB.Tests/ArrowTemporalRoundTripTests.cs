// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Round trips mixed nullable temporal values and their managed export schema.</summary>
public sealed class ArrowTemporalRoundTripTests
{
    /// <summary>UTC timestamp column.</summary>
    private const string ZonedColumn = "zoned";

    /// <summary>Duration column.</summary>
    private const string DurationColumn = "duration";

    /// <summary>Date column.</summary>
    private const string DateColumn = "date";

    /// <summary>Time column.</summary>
    private const string TimeColumn = "time";

    /// <summary>Local Column.</summary>
    private const string LocalColumn = "local";

    /// <summary>Row Count.</summary>
    private const long RowCount = 3;

    /// <summary>Checks the stream writer and reader for all five temporal carriers and nulls.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RoundTripsMixedTemporalRows()
    {
        var rows = Rows();
        await using var stream = new MemoryStream();
        await Assert.That(await ArrowIpc.WriteStreamAsync(rows.ToAsyncEnumerable(), Schema(), stream, CancellationToken.None)).IsEqualTo(RowCount);
        stream.Position = 0;
        var actual = await ArrowIpc.ReadStreamAsync(stream, CancellationToken.None).ToArrayAsync();
        await AssertRowsAsync(actual);
    }

    /// <summary>Checks that managed export preserves temporal types, units, timezone and values.</summary>
    /// <param name="file">Whether to export with file framing.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ManagedExportPreservesTemporalSchema(bool file)
    {
        await using var source = new MemoryStream();
        _ = await ArrowIpc.WriteStreamAsync(Rows().ToAsyncEnumerable(), Schema(), source, CancellationToken.None);
        source.Position = 0;
        var batch = await ArrowIpc.ReadBatchesAsync(source, CancellationToken.None).SingleAsync();
        await AssertSchemaAsync(batch);
        await using var output = new MemoryStream();
        var count = file
            ? await ArrowIpc.WriteFileAsync(batch, output, CancellationToken.None)
            : await ArrowIpc.WriteStreamAsync(batch, output, CancellationToken.None);
        await Assert.That(count).IsEqualTo(RowCount);
        output.Position = 0;
        var exported = file
            ? await ArrowIpc.ReadFileBatchesAsync(output, CancellationToken.None).SingleAsync()
            : await ArrowIpc.ReadBatchesAsync(output, CancellationToken.None).SingleAsync();
        await AssertSchemaAsync(exported);
        await Assert.That(exported.Fields.SequenceEqual(batch.Fields)).IsTrue();
        var expected = Expected();
        await Assert.That(exported.Length).IsEqualTo(expected.Length);
        for (var row = 0; row < expected.Length; row++)
        {
            for (var column = 0; column < exported.ColumnCount; column++)
            {
                await Assert.That(exported.GetValue(row, column)).IsEqualTo(expected[row][exported.GetName(column)]);
            }
        }
    }

    /// <summary>Creates the ordered temporal schema.</summary>
    /// <returns>Column names and CLR types.</returns>
    private static Dictionary<string, Type> Schema() => new()
    {
        [DateColumn] = typeof(DateOnly), [TimeColumn] = typeof(TimeOnly), [LocalColumn] = typeof(DateTime),
        [ZonedColumn] = typeof(DateTimeOffset), [DurationColumn] = typeof(TimeSpan),
    };

    /// <summary>Creates sparse, mixed-null temporal rows.</summary>
    /// <returns>Rows to write.</returns>
    private static IReadOnlyDictionary<string, object?>[] Rows() =>
    [
        new Dictionary<string, object?>
        {
            [DateColumn] = DateOnly.FromDateTime(DateTime.UnixEpoch).AddDays(-1), [TimeColumn] = new TimeOnly(TimeSpan.TicksPerDay - TimeSpan.TicksPerSecond + 1),
            [LocalColumn] = new DateTime(1969, 12, 31, 23, 59, 59, DateTimeKind.Unspecified),
            [ZonedColumn] = DateTimeOffset.UnixEpoch.ToOffset(TimeSpan.FromHours(1)), [DurationColumn] = TimeSpan.FromTicks(-TimeSpan.TicksPerMicrosecond),
        },
        new Dictionary<string, object?> { [TimeColumn] = TimeOnly.MinValue, [ZonedColumn] = null, [DurationColumn] = TimeSpan.Zero },
        new Dictionary<string, object?> { [DateColumn] = DateOnly.MaxValue, [LocalColumn] = new DateTime(2000, 2, 29, 0, 0, 0, DateTimeKind.Unspecified), [ZonedColumn] = DateTimeOffset.UnixEpoch },
    ];

    /// <summary>Creates expected values after conversion of zoned timestamps to UTC.</summary>
    /// <returns>Expected rows.</returns>
    private static IReadOnlyDictionary<string, object?>[] Expected() =>
    [
        new Dictionary<string, object?>
        {
            [DateColumn] = DateOnly.FromDateTime(DateTime.UnixEpoch).AddDays(-1), [TimeColumn] = new TimeOnly(TimeSpan.TicksPerDay - TimeSpan.TicksPerSecond + 1),
            [LocalColumn] = new DateTime(1969, 12, 31, 23, 59, 59, DateTimeKind.Unspecified),
            [ZonedColumn] = DateTimeOffset.UnixEpoch, [DurationColumn] = TimeSpan.FromTicks(-TimeSpan.TicksPerMicrosecond),
        },
        new Dictionary<string, object?> { [DateColumn] = null, [TimeColumn] = TimeOnly.MinValue, [LocalColumn] = null, [ZonedColumn] = null, [DurationColumn] = TimeSpan.Zero },
        new Dictionary<string, object?>
        {
            [DateColumn] = DateOnly.MaxValue, [TimeColumn] = null, [LocalColumn] = new DateTime(2000, 2, 29, 0, 0, 0, DateTimeKind.Unspecified),
            [ZonedColumn] = DateTimeOffset.UnixEpoch, [DurationColumn] = null,
        },
    ];

    /// <summary>Asserts ordered row values, types and timestamp semantics.</summary>
    /// <param name="actual">Decoded rows.</param>
    /// <returns>Test completion.</returns>
    private static async Task AssertRowsAsync(IReadOnlyDictionary<string, object?>[] actual)
    {
        var expected = Expected();
        await Assert.That(actual.Length).IsEqualTo(expected.Length);
        for (var row = 0; row < expected.Length; row++)
        {
            await Assert.That(actual[row].Keys.SequenceEqual(expected[row].Keys)).IsTrue();
            foreach (var value in expected[row])
            {
                await Assert.That(actual[row][value.Key]).IsEqualTo(value.Value);
                if (value.Value is not null)
                {
                    await Assert.That(actual[row][value.Key]!.GetType()).IsEqualTo(value.Value.GetType());
                }
            }
        }

        await Assert.That(((DateTime)actual[0][LocalColumn]!).Kind).IsEqualTo(DateTimeKind.Unspecified);
        await Assert.That(((DateTimeOffset)actual[0][ZonedColumn]!).Offset).IsEqualTo(TimeSpan.Zero);
    }

    /// <summary>Checks the Arrow temporal metadata selected by the row writer.</summary>
    /// <param name="batch">Decoded batch.</param>
    /// <returns>Test completion.</returns>
    private static async Task AssertSchemaAsync(ArrowManagedBatch batch)
    {
        byte[] kinds = [8, 9, 10, 10, 18];
        short[] units = [0, 3, 2, 2, 2];
        string?[] zones = [null, null, null, "UTC", null];
        await Assert.That(batch.ColumnCount).IsEqualTo(kinds.Length);
        for (var column = 0; column < kinds.Length; column++)
        {
            await Assert.That(batch.Fields[column].TemporalKind).IsEqualTo(kinds[column]);
            await Assert.That(batch.Fields[column].Unit).IsEqualTo(units[column]);
            await Assert.That(batch.Fields[column].TimeZone).IsEqualTo(zones[column]);
            await Assert.That(batch.Fields[column].Nullable).IsTrue();
        }
    }
}
