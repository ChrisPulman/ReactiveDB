// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks compressed scalar rows and managed slices.</summary>
public sealed class ArrowLz4ScalarTests
{
    /// <summary>The exact decimal field.</summary>
    private const string Amount = "amount";

    /// <summary>The Decimal128 field.</summary>
    private const string SmallAmount = "smallAmount";

    /// <summary>The year-month interval field.</summary>
    private const string YearMonth = "yearMonth";

    /// <summary>The day-time interval field.</summary>
    private const string DayTime = "dayTime";

    /// <summary>The month-day-nanosecond interval field.</summary>
    private const string MonthDayNanosecond = "monthDayNanosecond";

    /// <summary>The null-only field.</summary>
    private const string NullField = "null";

    /// <summary>The maximum Decimal256 precision.</summary>
    private const int Precision = 76;

    /// <summary>The Decimal128 precision.</summary>
    private const int SmallPrecision = 38;

    /// <summary>The Decimal128 storage width.</summary>
    private const int SmallBitWidth = 128;

    /// <summary>The decimal scale.</summary>
    private const int Scale = 3;

    /// <summary>The Decimal256 storage width.</summary>
    private const int BitWidth = 256;

    /// <summary>The decimal coefficient radix.</summary>
    private const int Radix = 10;

    /// <summary>The first retained source row.</summary>
    private const int SliceStart = 1;

    /// <summary>The number of retained rows.</summary>
    private const int SliceLength = 2;

    /// <summary>Round-trips decimal values, interval extrema, and nulls in compressed row streams and files.</summary>
    /// <param name="file">Whether to use file framing.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CompressedRowsPreserveScalars(bool file)
    {
        var expected = Rows();
        await using var output = new MemoryStream();
        var count = file
            ? await ArrowIpc.WriteLz4FileAsync(expected.ToAsyncEnumerable(), Schema(), Descriptors(), output, CancellationToken.None)
            : await ArrowIpc.WriteLz4StreamAsync(expected.ToAsyncEnumerable(), Schema(), Descriptors(), output, CancellationToken.None);
        await Assert.That(count).IsEqualTo((long)expected.Length);
        output.Position = 0;
        var actual = await (file
            ? ArrowIpc.ReadFileBatchesAsync(output, CancellationToken.None)
            : ArrowIpc.ReadBatchesAsync(output, CancellationToken.None)).SingleAsync();
        await Assert.That(actual.Length).IsEqualTo(expected.Length);
        await AssertRowsAsync(expected, 0, actual);
    }

    /// <summary>Retains scalar metadata and values through a compressed nonzero managed slice.</summary>
    /// <param name="file">Whether to use file framing.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CompressedManagedSlicePreservesScalars(bool file)
    {
        var expected = Rows();
        await using var source = new MemoryStream();
        _ = await ArrowIpc.WriteStreamAsync(expected.ToAsyncEnumerable(), Schema(), Descriptors(), source, CancellationToken.None);
        source.Position = 0;
        var batch = await ArrowIpc.ReadBatchesAsync(source, CancellationToken.None).SingleAsync();
        var slice = batch.Slice(SliceStart, SliceLength);
        await using var output = new MemoryStream();
        var count = file
            ? await ArrowIpc.WriteLz4FileAsync(slice, output, CancellationToken.None)
            : await ArrowIpc.WriteLz4StreamAsync(slice, output, CancellationToken.None);
        await Assert.That(count).IsEqualTo((long)SliceLength);
        output.Position = 0;
        var actual = await (file
            ? ArrowIpc.ReadFileBatchesAsync(output, CancellationToken.None)
            : ArrowIpc.ReadBatchesAsync(output, CancellationToken.None)).SingleAsync();
        await Assert.That(actual.Fields.SequenceEqual(batch.Fields)).IsTrue();
        await Assert.That(actual.Length).IsEqualTo(SliceLength);
        await AssertRowsAsync(expected, SliceStart, actual);
    }

    /// <summary>Writes schema-only output for empty scalar rows.</summary>
    /// <param name="file">Whether to use file framing.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task EmptyRowsProduceReadableOutput(bool file)
    {
        var rows = Array.Empty<IReadOnlyDictionary<string, object?>>().ToAsyncEnumerable();
        await using var output = new MemoryStream();
        var count = file
            ? await ArrowIpc.WriteLz4FileAsync(rows, Schema(), Descriptors(), output, CancellationToken.None)
            : await ArrowIpc.WriteLz4StreamAsync(rows, Schema(), Descriptors(), output, CancellationToken.None);
        await Assert.That(count).IsEqualTo(0L);
        output.Position = 0;
        var batches = await (file
            ? ArrowIpc.ReadFileBatchesAsync(output, CancellationToken.None)
            : ArrowIpc.ReadBatchesAsync(output, CancellationToken.None)).ToArrayAsync();
        await Assert.That(batches.Length).IsEqualTo(0);
        await Assert.That(output.CanWrite).IsTrue();
    }

    /// <summary>Rejects null and incomplete decimal descriptor maps before writing.</summary>
    /// <param name="file">Whether to use file framing.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CompressedRowsRejectInvalidDescriptorMaps(bool file)
    {
        var rows = Array.Empty<IReadOnlyDictionary<string, object?>>().ToAsyncEnumerable();
        await using var output = new MemoryStream();
        if (file)
        {
            await Assert.That(async () => await ArrowIpc.WriteLz4FileAsync(rows, Schema(), null!, output, CancellationToken.None)).Throws<ArgumentNullException>();
            await Assert.That(async () => await ArrowIpc.WriteLz4FileAsync(rows, Schema(), new Dictionary<string, ArrowDecimalType>(), output, CancellationToken.None)).Throws<ArgumentException>();
        }
        else
        {
            await Assert.That(async () => await ArrowIpc.WriteLz4StreamAsync(rows, Schema(), null!, output, CancellationToken.None)).Throws<ArgumentNullException>();
            await Assert.That(async () => await ArrowIpc.WriteLz4StreamAsync(rows, Schema(), new Dictionary<string, ArrowDecimalType>(), output, CancellationToken.None)).Throws<ArgumentException>();
        }

        await Assert.That(output.Length).IsEqualTo(0L);
    }

    /// <summary>Compares the decimal declaration and each scalar value against the source rows.</summary>
    /// <param name="expected">The source rows.</param>
    /// <param name="offset">The first source row to compare.</param>
    /// <param name="actual">The decoded batch.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertRowsAsync(IReadOnlyDictionary<string, object?>[] expected, int offset, ArrowManagedBatch actual)
    {
        await Assert.That(actual.ColumnCount).IsEqualTo(Schema().Count);
        await Assert.That(actual.GetDecimalType(0)).IsEqualTo(Descriptors()[Amount]);
        await Assert.That(actual.GetDecimalType(1)).IsEqualTo(Descriptors()[SmallAmount]);
        for (var row = 0; row < actual.Length; row++)
        {
            for (var column = 0; column < actual.ColumnCount; column++)
            {
                await Assert.That(actual.GetValue(row, column)).IsEqualTo(expected[row + offset][actual.GetName(column)]);
            }
        }
    }

    /// <summary>Creates the ordered scalar schema.</summary>
    /// <returns>The schema.</returns>
    private static Dictionary<string, Type> Schema() => new()
    {
        [Amount] = typeof(ArrowDecimalValue),
        [SmallAmount] = typeof(ArrowDecimalValue),
        [YearMonth] = typeof(ArrowYearMonthInterval),
        [DayTime] = typeof(ArrowDayTimeInterval),
        [MonthDayNanosecond] = typeof(ArrowMonthDayNanosecondInterval),
        [NullField] = typeof(DBNull),
    };

    /// <summary>Creates the decimal field declarations.</summary>
    /// <returns>The descriptor map.</returns>
    private static Dictionary<string, ArrowDecimalType> Descriptors() => new() { [Amount] = new(Precision, Scale, BitWidth), [SmallAmount] = new(SmallPrecision, Scale, SmallBitWidth) };

    /// <summary>Creates scalar extrema and nullable values.</summary>
    /// <returns>The ordered rows.</returns>
    private static IReadOnlyDictionary<string, object?>[] Rows()
    {
        var maximum = BigInteger.Pow(Radix, Precision) - BigInteger.One;
        var smallMaximum = BigInteger.Pow(Radix, SmallPrecision) - BigInteger.One;
        return
        [
            new Dictionary<string, object?>
            {
                [Amount] = new ArrowDecimalValue(maximum, Scale),
                [SmallAmount] = new ArrowDecimalValue(smallMaximum, Scale),
                [YearMonth] = new ArrowYearMonthInterval(int.MinValue),
                [DayTime] = new ArrowDayTimeInterval(int.MinValue, int.MaxValue),
                [MonthDayNanosecond] = new ArrowMonthDayNanosecondInterval(int.MinValue, int.MaxValue, long.MinValue),
                [NullField] = null,
            },
            new Dictionary<string, object?> { [Amount] = null, [SmallAmount] = null, [YearMonth] = null, [DayTime] = null, [MonthDayNanosecond] = null, [NullField] = null },
            new Dictionary<string, object?>
            {
                [Amount] = new ArrowDecimalValue(-maximum, Scale),
                [SmallAmount] = new ArrowDecimalValue(-smallMaximum, Scale),
                [YearMonth] = new ArrowYearMonthInterval(int.MaxValue),
                [DayTime] = new ArrowDayTimeInterval(int.MaxValue, int.MinValue),
                [MonthDayNanosecond] = new ArrowMonthDayNanosecondInterval(int.MaxValue, int.MinValue, long.MaxValue),
                [NullField] = null,
            },
        ];
    }
}
