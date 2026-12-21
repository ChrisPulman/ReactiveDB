// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB;

/// <summary>Exact Arrow temporal value decoding.</summary>
public static partial class ArrowIpc
{
    /// <summary>Decodes fixed-width temporal values, preserving null slots.</summary>
    /// <param name="validity">The validated validity bitmap.</param>
    /// <param name="data">The value buffer.</param>
    /// <param name="rows">The row count.</param>
    /// <param name="field">The temporal field.</param>
    /// <returns>The decoded temporal values.</returns>
    /// <exception cref="FormatException">A value is out of range or cannot be represented exactly.</exception>
    private static object?[] ReadTemporal(ReadOnlyMemory<byte> validity, ReadOnlyMemory<byte> data, int rows, in ArrowIpcField field)
    {
        var width = field.ByteWidth;
        if (data.Length < (long)rows * width)
        {
            throw new FormatException($"Arrow temporal buffer for field '{field.Name}' is too short.");
        }

        var values = new object?[rows];
        for (var row = 0; row < rows; row++)
        {
            if (IsNull(validity.Span, row))
            {
                continue;
            }

            var bytes = data.Span.Slice(row * width, width);
            var value = width == sizeof(int) ? BinaryPrimitives.ReadInt32LittleEndian(bytes) : BinaryPrimitives.ReadInt64LittleEndian(bytes);
            try
            {
                values[row] = DecodeTemporal(value, field);
            }
            catch (Exception exception) when (exception is OverflowException or ArgumentOutOfRangeException)
            {
                throw new FormatException($"Arrow temporal value for field '{field.Name}' is out of range.", exception);
            }
        }

        return values;
    }

    /// <summary>Converts one temporal value using checked, exact arithmetic.</summary>
    /// <param name="value">The signed encoded value.</param>
    /// <param name="field">The temporal schema.</param>
    /// <returns>The corresponding CLR temporal value.</returns>
    /// <exception cref="FormatException">The value has unsupported precision or is malformed.</exception>
    private static object DecodeTemporal(long value, in ArrowIpcField field)
    {
        if (field.TemporalKind == DateType)
        {
            const long millisecondsPerDay = 86_400_000;
            if (field.Unit == 1 && value % millisecondsPerDay != 0)
            {
                throw new FormatException("Arrow date64 values must represent whole days.");
            }

            var days = field.Unit == 0 ? value : value / millisecondsPerDay;
            return DateOnly.FromDayNumber(checked((int)(DateOnly.FromDateTime(DateTime.UnixEpoch).DayNumber + days)));
        }

        var ticks = TemporalTicks(value, field.Unit);
        return field.TemporalKind switch
        {
            TimeType => new TimeOnly(ticks),
            DurationType => new TimeSpan(ticks),
            _ when !string.IsNullOrEmpty(field.TimeZone) => new DateTimeOffset(checked(DateTime.UnixEpoch.Ticks + ticks), TimeSpan.Zero),
            _ => new DateTime(checked(DateTime.UnixEpoch.Ticks + ticks), DateTimeKind.Unspecified),
        };
    }

    /// <summary>Converts Arrow time units to ticks without rounding.</summary>
    /// <param name="value">The encoded temporal quantity.</param>
    /// <param name="unit">Seconds, milliseconds, microseconds, or nanoseconds.</param>
    /// <returns>The exact tick quantity.</returns>
    /// <exception cref="FormatException">Nanoseconds are not tick aligned or the unit is unknown.</exception>
    private static long TemporalTicks(long value, short unit) => unit switch
    {
        0 => checked(value * TimeSpan.TicksPerSecond),
        1 => checked(value * TimeSpan.TicksPerMillisecond),
        MicrosecondUnit => checked(value * TimeSpan.TicksPerMicrosecond),
        _ when value % NanosPerTick == 0 => value / NanosPerTick,
        _ => throw new FormatException("Arrow nanosecond values must be exactly representable as ticks."),
    };
}
