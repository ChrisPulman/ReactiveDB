// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Checks interval row ingestion and managed slice export.</summary>
public sealed class ArrowIntervalTests
{
    /// <summary>The year-month field.</summary>
    private const string YearMonth = "yearMonth";

    /// <summary>The day-time field.</summary>
    private const string DayTime = "dayTime";

    /// <summary>The month-day-nanosecond field.</summary>
    private const string MonthDayNanosecond = "monthDayNanosecond";

    /// <summary>The all-null field.</summary>
    private const string NullField = "null";

    /// <summary>The nonzero source slice offset.</summary>
    private const int SliceStart = 1;

    /// <summary>The retained row count.</summary>
    private const int SliceLength = 3;

    /// <summary>Preserves component extrema, mixed signs and nulls through row APIs.</summary>
    /// <param name="file">Whether to use IPC file framing.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RoundTripsIntervalRows(bool file)
    {
        var expected = Rows();
        await using var stream = new MemoryStream();
        var count = file
            ? await ArrowIpc.WriteFileAsync(expected.ToAsyncEnumerable(), Schema(), stream, CancellationToken.None)
            : await ArrowIpc.WriteStreamAsync(expected.ToAsyncEnumerable(), Schema(), stream, CancellationToken.None);
        await Assert.That(count).IsEqualTo((long)expected.Length);
        stream.Position = 0;
        var actual = await (file
            ? ArrowIpc.ReadFileAsync(stream, CancellationToken.None)
            : ArrowIpc.ReadStreamAsync(stream, CancellationToken.None)).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(expected.Length);
        for (var row = 0; row < expected.Length; row++)
        {
            foreach (var field in Schema().Keys)
            {
                await Assert.That(actual[row][field]).IsEqualTo(expected[row][field]);
            }
        }
    }

    /// <summary>Retains interval schema and values when exporting a nonzero managed slice.</summary>
    /// <param name="file">Whether to use IPC file framing.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ManagedSlicePreservesIntervals(bool file)
    {
        var expected = Rows();
        await using var source = new MemoryStream();
        _ = await ArrowIpc.WriteStreamAsync(expected.ToAsyncEnumerable(), Schema(), source, CancellationToken.None);
        source.Position = 0;
        var batch = await ArrowIpc.ReadBatchesAsync(source, CancellationToken.None).SingleAsync();
        var slice = batch.Slice(SliceStart, SliceLength);
        await using var output = new MemoryStream();
        var count = file
            ? await ArrowIpc.WriteFileAsync(slice, output, CancellationToken.None)
            : await ArrowIpc.WriteStreamAsync(slice, output, CancellationToken.None);
        await Assert.That(count).IsEqualTo((long)SliceLength);
        output.Position = 0;
        var actual = await (file
            ? ArrowIpc.ReadFileBatchesAsync(output, CancellationToken.None)
            : ArrowIpc.ReadBatchesAsync(output, CancellationToken.None)).SingleAsync();
        await Assert.That(actual.Length).IsEqualTo(SliceLength);
        await Assert.That(actual.Fields.SequenceEqual(batch.Fields)).IsTrue();
        await Assert.That(actual.ColumnCount).IsEqualTo(Schema().Count);
        for (var row = 0; row < SliceLength; row++)
        {
            for (var column = 0; column < actual.ColumnCount; column++)
            {
                await Assert.That(actual.GetValue(row, column)).IsEqualTo(expected[row + SliceStart][actual.GetName(column)]);
            }
        }
    }

    /// <summary>Creates the ordinary CLR interval schema and an all-null column.</summary>
    /// <returns>The ordered schema.</returns>
    private static Dictionary<string, Type> Schema() => new()
    {
        [YearMonth] = typeof(ArrowYearMonthInterval),
        [DayTime] = typeof(ArrowDayTimeInterval),
        [MonthDayNanosecond] = typeof(ArrowMonthDayNanosecondInterval),
        [NullField] = typeof(DBNull),
    };

    /// <summary>Creates signed component extrema, nulls and zero values.</summary>
    /// <returns>Rows with every schema field present.</returns>
    private static IReadOnlyDictionary<string, object?>[] Rows() =>
    [
        Row(default(ArrowYearMonthInterval), default(ArrowDayTimeInterval), default(ArrowMonthDayNanosecondInterval)),
        Row(new ArrowYearMonthInterval(int.MinValue), new ArrowDayTimeInterval(int.MinValue, int.MaxValue), new ArrowMonthDayNanosecondInterval(int.MinValue, int.MaxValue, long.MinValue)),
        Row(null, null, null),
        Row(new ArrowYearMonthInterval(int.MaxValue), new ArrowDayTimeInterval(int.MaxValue, int.MinValue), new ArrowMonthDayNanosecondInterval(int.MaxValue, int.MinValue, long.MaxValue)),
    ];

    /// <summary>Creates one complete row including its null-only field.</summary>
    /// <param name="yearMonth">The year-month value.</param>
    /// <param name="dayTime">The day-time value.</param>
    /// <param name="monthDayNanosecond">The month-day-nanosecond value.</param>
    /// <returns>The complete row.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Dictionary<string, object?> Row(
        ArrowYearMonthInterval? yearMonth,
        ArrowDayTimeInterval? dayTime,
        ArrowMonthDayNanosecondInterval? monthDayNanosecond) => new()
    { [YearMonth] = yearMonth, [DayTime] = dayTime, [MonthDayNanosecond] = monthDayNanosecond, [NullField] = null };
}
