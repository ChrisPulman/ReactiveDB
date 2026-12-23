// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks exact scalar values in run-end encoded columns.</summary>
public sealed class ArrowRunScalarTests
{
    /// <summary>Decimal column name.</summary>
    private const string Amount = "amount";

    /// <summary>Date column name.</summary>
    private const string Date = "date";

    /// <summary>Time column name.</summary>
    private const string Time = "time";

    /// <summary>Null column name.</summary>
    private const string Empty = "empty";

    /// <summary>Single precision column name.</summary>
    private const string Single = "single";

    /// <summary>Double precision column name.</summary>
    private const string Double = "double";

    /// <summary>Decimal precision.</summary>
    private const int Precision = 76;

    /// <summary>Decimal scale.</summary>
    private const int Scale = 3;

    /// <summary>Decimal storage width in bits.</summary>
    private const int DecimalWidth = 256;

    /// <summary>Decimal coefficient radix.</summary>
    private const int Radix = 10;

    /// <summary>Bit pattern of negative single precision zero.</summary>
    private const int SingleNegativeZero = unchecked((int)0x80000000);

    /// <summary>First single precision NaN payload.</summary>
    private const int SingleNanFirst = 0x7fc00001;

    /// <summary>Second single precision NaN payload.</summary>
    private const int SingleNanSecond = 0x7fc00002;

    /// <summary>Bit pattern of negative double precision zero.</summary>
    private const long DoubleNegativeZero = long.MinValue;

    /// <summary>First double precision NaN payload.</summary>
    private const long DoubleNanFirst = 0x7ff8000000000001;

    /// <summary>Second double precision NaN payload.</summary>
    private const long DoubleNanSecond = 0x7ff8000000000002;

    /// <summary>Time column index.</summary>
    private const int TimeIndex = 2;

    /// <summary>Null column index.</summary>
    private const int EmptyIndex = 3;

    /// <summary>Single precision column index.</summary>
    private const int SingleIndex = 4;

    /// <summary>Double precision column index.</summary>
    private const int DoubleIndex = 5;

    /// <summary>Hour of the first nonzero time.</summary>
    private const int FirstHour = 12;

    /// <summary>Minute of the first nonzero time.</summary>
    private const int FirstMinute = 34;

    /// <summary>Hour of the last time.</summary>
    private const int LastHour = 23;

    /// <summary>Minute of the last time.</summary>
    private const int LastMinute = 59;

    /// <summary>Round trips decimal, temporal, Null and exact floating-point values.</summary>
    /// <param name="file">Whether to use file framing.</param>
    /// <param name="width">The run-end integer width in bits.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, 16)]
    [Arguments(false, 32)]
    [Arguments(false, 64)]
    [Arguments(true, 16)]
    [Arguments(true, 32)]
    [Arguments(true, 64)]
    public async Task RoundTripsScalarValues(bool file, int width)
    {
        var decimalType = new ArrowDecimalType(Precision, Scale, DecimalWidth);
        var schema = new Dictionary<string, ArrowNestedType>
        {
            [Amount] = ArrowNestedType.RunEndEncoded(ArrowNestedType.Decimal(decimalType), width),
            [Date] = ArrowNestedType.RunEndEncoded(ArrowNestedType.Scalar(typeof(DateOnly)), width),
            [Time] = ArrowNestedType.RunEndEncoded(ArrowNestedType.Scalar(typeof(TimeOnly)), width),
            [Empty] = ArrowNestedType.RunEndEncoded(ArrowNestedType.Scalar(typeof(DBNull)), width),
            [Single] = ArrowNestedType.RunEndEncoded(ArrowNestedType.Scalar(typeof(float)), width),
            [Double] = ArrowNestedType.RunEndEncoded(ArrowNestedType.Scalar(typeof(double)), width),
        };
        var maximum = BigInteger.Pow(Radix, Precision) - BigInteger.One;
        object?[] amounts =
        [
            new ArrowDecimalValue(maximum, Scale), new ArrowDecimalValue(maximum, Scale), null,
            new ArrowDecimalValue(-maximum, Scale), new ArrowDecimalValue(BigInteger.One, Scale), new ArrowDecimalValue(BigInteger.One, Scale),
        ];
        object?[] dates = [DateOnly.MinValue, DateOnly.MinValue, null, DateOnly.FromDateTime(DateTime.UnixEpoch).AddDays(-1), DateOnly.MaxValue, DateOnly.MaxValue];
        object?[] times = [TimeOnly.MinValue, TimeOnly.MinValue, null, new TimeOnly(FirstHour, FirstMinute), new TimeOnly(LastHour, LastMinute), new TimeOnly(LastHour, LastMinute)];
        int?[] singleBits = [0, SingleNegativeZero, null, SingleNanFirst, SingleNanSecond, SingleNanSecond];
        long?[] doubleBits = [0, DoubleNegativeZero, null, DoubleNanFirst, DoubleNanSecond, DoubleNanSecond];
        var rows = new IReadOnlyDictionary<string, object?>[amounts.Length];
        for (var row = 0; row < rows.Length; row++)
        {
            rows[row] = new Dictionary<string, object?>
            {
                [Amount] = amounts[row],
                [Date] = dates[row],
                [Time] = times[row],
                [Empty] = null,
                [Single] = singleBits[row] is int single ? BitConverter.Int32BitsToSingle(single) : null,
                [Double] = doubleBits[row] is long number ? BitConverter.Int64BitsToDouble(number) : null,
            };
        }

        await using var output = new MemoryStream();
        var count = file
            ? await ArrowIpc.WriteNestedFileAsync(rows.ToAsyncEnumerable(), schema, ArrowIpcCompression.None, output, CancellationToken.None)
            : await ArrowIpc.WriteNestedStreamAsync(rows.ToAsyncEnumerable(), schema, ArrowIpcCompression.None, output, CancellationToken.None);
        await Assert.That(count).IsEqualTo((long)rows.Length);
        output.Position = 0;
        var batch = await (file
            ? ArrowIpc.ReadFileBatchesAsync(output, CancellationToken.None)
            : ArrowIpc.ReadBatchesAsync(output, CancellationToken.None)).SingleAsync();
        await Assert.That(batch.Length).IsEqualTo(rows.Length);
        await Assert.That(batch.ColumnCount).IsEqualTo(schema.Count);
        await Assert.That(batch.GetDecimalType(0)).IsEqualTo(decimalType);
        for (var column = 1; column < batch.ColumnCount; column++)
        {
            await Assert.That(batch.GetDecimalType(column)).IsNull();
        }

        await AssertValuesAsync(batch, rows);
    }

    /// <summary>Checks each decoded value, including floating-point bit patterns.</summary>
    /// <param name="batch">The decoded batch.</param>
    /// <param name="rows">The original rows.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertValuesAsync(ArrowManagedBatch batch, IReadOnlyDictionary<string, object?>[] rows)
    {
        for (var row = 0; row < rows.Length; row++)
        {
            await Assert.That(batch.GetValue(row, 0)).IsEqualTo(rows[row][Amount]);
            await Assert.That(batch.GetValue(row, 1)).IsEqualTo(rows[row][Date]);
            await Assert.That(batch.GetValue(row, TimeIndex)).IsEqualTo(rows[row][Time]);
            await Assert.That(batch.GetValue(row, EmptyIndex)).IsNull();
            if (rows[row][Single] is float single)
            {
                await Assert.That(BitConverter.SingleToInt32Bits((float)batch.GetValue(row, SingleIndex)!)).IsEqualTo(BitConverter.SingleToInt32Bits(single));
            }
            else
            {
                await Assert.That(batch.GetValue(row, SingleIndex)).IsNull();
            }

            if (rows[row][Double] is double number)
            {
                await Assert.That(BitConverter.DoubleToInt64Bits((double)batch.GetValue(row, DoubleIndex)!)).IsEqualTo(BitConverter.DoubleToInt64Bits(number));
            }
            else
            {
                await Assert.That(batch.GetValue(row, DoubleIndex)).IsNull();
            }
        }
    }
}
