// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB;

/// <summary>Exact Arrow interval encoding and decoding.</summary>
public static partial class ArrowIpc
{
    /// <summary>The Arrow year-month interval unit.</summary>
    private const short YearMonthIntervalUnit = 0;

    /// <summary>The Arrow day-time interval unit.</summary>
    private const short DayTimeIntervalUnit = 1;

    /// <summary>The Arrow month-day-nanosecond interval unit.</summary>
    private const short MonthDayNanosecondUnit = 2;

    /// <summary>Decodes signed interval components without normalization.</summary>
    /// <param name="validity">The validated validity bitmap.</param>
    /// <param name="data">The interval value buffer.</param>
    /// <param name="rows">The row count.</param>
    /// <param name="field">The validated interval field.</param>
    /// <returns>Exact interval values with null slots preserved.</returns>
    /// <exception cref="FormatException">The interval buffer is too short.</exception>
    private static object?[] ReadIntervals(ReadOnlyMemory<byte> validity, ReadOnlyMemory<byte> data, int rows, in ArrowIpcField field)
    {
        var width = field.ByteWidth;
        if (data.Length < (long)rows * width)
        {
            throw new FormatException($"Arrow interval buffer for field '{field.Name}' is too short.");
        }

        var values = new object?[rows];
        for (var row = 0; row < rows; row++)
        {
            if (IsNull(validity.Span, row))
            {
                continue;
            }

            var bytes = data.Span.Slice(row * width, width);
            values[row] = field.IntervalUnit switch
            {
                YearMonthIntervalUnit => new ArrowYearMonthInterval(BinaryPrimitives.ReadInt32LittleEndian(bytes)),
                DayTimeIntervalUnit => new ArrowDayTimeInterval(BinaryPrimitives.ReadInt32LittleEndian(bytes), BinaryPrimitives.ReadInt32LittleEndian(bytes[sizeof(int)..])),
                _ => new ArrowMonthDayNanosecondInterval(
                    BinaryPrimitives.ReadInt32LittleEndian(bytes),
                    BinaryPrimitives.ReadInt32LittleEndian(bytes[sizeof(int)..]),
                    BinaryPrimitives.ReadInt64LittleEndian(bytes[sizeof(long)..])),
            };
        }

        return values;
    }

    /// <summary>Writes signed little-endian interval components without normalization.</summary>
    /// <param name="values">Values matching the validated interval unit.</param>
    /// <param name="body">The message body.</param>
    /// <param name="buffers">The buffer offset and length words.</param>
    /// <param name="unit">The validated Arrow interval unit.</param>
    private static void WriteIntervals(ReadOnlySpan<object?> values, MemoryStream body, List<long> buffers, short unit)
    {
        var width = unit switch
        {
            YearMonthIntervalUnit => sizeof(int),
            DayTimeIntervalUnit => sizeof(long),
            _ => sizeof(int) + sizeof(int) + sizeof(long),
        };
        var data = ReserveBuffer(body, buffers, checked(values.Length * width));
        for (var row = 0; row < values.Length; row++)
        {
            if (values[row] is not { } value)
            {
                continue;
            }

            var bytes = data.Slice(row * width, width);
            switch (unit)
            {
                case YearMonthIntervalUnit:
                {
                    BinaryPrimitives.WriteInt32LittleEndian(bytes, ((ArrowYearMonthInterval)value).Months);
                    break;
                }

                case DayTimeIntervalUnit:
                {
                    var dayTime = (ArrowDayTimeInterval)value;
                    BinaryPrimitives.WriteInt32LittleEndian(bytes, dayTime.Days);
                    BinaryPrimitives.WriteInt32LittleEndian(bytes[sizeof(int)..], dayTime.Milliseconds);
                    break;
                }

                default:
                {
                    var monthDay = (ArrowMonthDayNanosecondInterval)value;
                    BinaryPrimitives.WriteInt32LittleEndian(bytes, monthDay.Months);
                    BinaryPrimitives.WriteInt32LittleEndian(bytes[sizeof(int)..], monthDay.Days);
                    BinaryPrimitives.WriteInt64LittleEndian(bytes[sizeof(long)..], monthDay.Nanoseconds);
                    break;
                }
            }
        }
    }
}
