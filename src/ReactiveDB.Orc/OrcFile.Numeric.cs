// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB;

/// <summary>Reads Apache ORC column data.</summary>
public static partial class OrcFile
{
    /// <summary>Decodes primitive numeric values from an ORC data stream.</summary>
    /// <param name="type">The physical type and file calendar.</param>
    /// <param name="streams">Encoded data and settings.</param>
    /// <param name="count">The required value count.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The decoded boxed values.</returns>
    private static object?[] NumericValues(OrcType type, ColumnStreams streams, int count, CancellationToken token)
    {
        var kind = type.Kind;
        var data = streams.Get(1);
        const int booleanKind = 0;
        const int byteKind = 1;
        const int floatKind = 5;
        const int doubleKind = 6;
        token.ThrowIfCancellationRequested();
        if (kind is floatKind or doubleKind)
        {
            return NumericFloatingValues(kind, data, count, token);
        }

        if (kind == booleanKind)
        {
            var bits = DecodeBits(data, count, token);
            var booleans = new object?[count];
            for (var index = 0; index < count; index++)
            {
                token.ThrowIfCancellationRequested();
                booleans[index] = bits[index];
            }

            return booleans;
        }

        if (kind == byteKind)
        {
            var bytes = DecodeBytes(data, count, token);
            var values = new object?[count];
            for (var index = 0; index < count; index++)
            {
                token.ThrowIfCancellationRequested();
                values[index] = unchecked((sbyte)bytes[index]);
            }

            return values;
        }

        var integers = Integers(data, count, true, streams.V2, token);
        var result = new object?[count];
        for (var index = 0; index < count; index++)
        {
            token.ThrowIfCancellationRequested();
            result[index] = BoxNumericInteger(kind, integers[index], type.Calendar);
        }

        return result;
    }

    /// <summary>Decodes fixed width floating point values.</summary>
    /// <param name="kind">The numeric kind.</param>
    /// <param name="data">The encoded values.</param>
    /// <param name="count">The value count.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>Boxed floating point values.</returns>
    /// <exception cref="FormatException">The stream length is invalid.</exception>
    private static object?[] NumericFloatingValues(int kind, ReadOnlySpan<byte> data, int count, CancellationToken token)
    {
        const int floatKind = 5;
        var width = kind == floatKind ? sizeof(float) : sizeof(double);
        if (data.Length != (long)count * width)
        {
            throw new FormatException("Invalid floating point stream length.");
        }

        var result = new object?[count];
        for (var index = 0; index < count; index++)
        {
            token.ThrowIfCancellationRequested();
            var bytes = data.Slice(index * width, width);
            if (kind == floatKind)
            {
                result[index] = BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(bytes));
            }
            else
            {
                result[index] = BitConverter.Int64BitsToDouble(BinaryPrimitives.ReadInt64LittleEndian(bytes));
            }
        }

        return result;
    }

    /// <summary>Boxes an integer in its declared ORC type.</summary>
    /// <param name="kind">The declared kind.</param>
    /// <param name="value">The decoded value.</param>
    /// <param name="calendar">Calendar used by date columns.</param>
    /// <returns>The boxed typed value.</returns>
    /// <exception cref="FormatException">The value exceeds its type range.</exception>
    private static object BoxNumericInteger(int kind, long value, OrcCalendar calendar)
    {
        const int shortKind = 2;
        const int intKind = 3;
        const int longKind = 4;
        if (kind == longKind)
        {
            return value;
        }

        if (kind == shortKind)
        {
            return value is >= short.MinValue and <= short.MaxValue ? (short)value : throw new FormatException("ORC short overflow.");
        }

        if (kind == intKind)
        {
            return value is >= int.MinValue and <= int.MaxValue ? (int)value : throw new FormatException("ORC integer overflow.");
        }

        return CalendarDate(value, calendar);
    }

    /// <summary>Materializes signed Unix days under the writer calendar.</summary>
    /// <param name="value">Days since the Unix epoch.</param>
    /// <param name="calendar">File calendar.</param>
    /// <returns>Original civil date.</returns>
    /// <exception cref="FormatException">Out-of-range date.</exception>
    private static DateOnly CalendarDate(long value, OrcCalendar calendar)
    {
        var epoch = DateOnly.FromDateTime(DateTime.UnixEpoch).DayNumber;
        if (calendar == OrcCalendar.JulianGregorian && value < CutoverDay)
        {
            return JulianDate(value + epoch);
        }

        if (value < -epoch || value > DateOnly.MaxValue.DayNumber - epoch)
        {
            throw new FormatException("Numeric value is outside the type range.");
        }

        return DateOnly.FromDayNumber(epoch + (int)value);
    }
}
