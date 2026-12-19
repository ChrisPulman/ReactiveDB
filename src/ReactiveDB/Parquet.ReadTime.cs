// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>TIME annotation validation and conversion.</summary>
public static partial class Parquet
{
    /// <summary>Ticks per millisecond.</summary>
    private const int ReadTimeMillisecondTicks = 10_000;

    /// <summary>Ticks per microsecond.</summary>
    private const int ReadTimeMicrosecondTicks = 10;

    /// <summary>Nanoseconds per tick.</summary>
    private const int ReadTimeTickNanoseconds = 100;

    /// <summary>Converts TIME logical annotations to <see cref="TimeOnly"/>.</summary>
    /// <param name="field">Column schema metadata.</param>
    /// <param name="physical">Physical type identifier.</param>
    /// <param name="values">Decoded physical values, retaining nulls.</param>
    /// <returns>Whether the column carries a TIME logical annotation.</returns>
    /// <exception cref="FormatException">TIME metadata or values are invalid.</exception>
    private static bool ReadConvertTime(Dictionary<int, object> field, long physical, object?[] values)
    {
        if (!field.TryGetValue(ReadLogicalTypeField, out var logical) || !ReadStruct(logical).TryGetValue(ReadValue7, out var payload))
        {
            return false;
        }

        var (unit, _) = ReadModernTimestamp(ReadStruct(logical), payload);
        ReadValidateTime(field, physical, unit);
        for (var row = 0; row < values.Length; row++)
        {
            if (values[row] is { } value)
            {
                values[row] = ReadTimeValue(value, unit);
            }
        }

        return true;
    }

    /// <summary>Validates TIME storage and any legacy converted type.</summary>
    /// <param name="field">Column schema metadata.</param>
    /// <param name="physical">Physical type identifier.</param>
    /// <param name="unit">Unit identifier: 1 milliseconds, 2 microseconds, 3 nanoseconds.</param>
    /// <exception cref="FormatException">The storage or converted type does not match.</exception>
    private static void ReadValidateTime(Dictionary<int, object> field, long physical, int unit)
    {
        if (physical != (unit == 1 ? 1 : ReadValue2) || (field.ContainsKey(ReadValue6) && (unit == ReadValue3 || ReadNumber(field, ReadValue6) != unit + ReadValue6)))
        {
            throw new FormatException("TIME requires INT32 milliseconds or INT64 microseconds or nanoseconds with matching metadata.");
        }
    }

    /// <summary>Converts a count since midnight to an exact time of day.</summary>
    /// <param name="value">INT32 or INT64 units since midnight.</param>
    /// <param name="unit">Unit identifier: 1 milliseconds, 2 microseconds, 3 nanoseconds.</param>
    /// <returns>The time of day.</returns>
    /// <exception cref="FormatException">The value is outside one day or finer than a tick.</exception>
    private static TimeOnly ReadTimeValue(object value, int unit)
    {
        var count = unit == 1 ? (int)value : (long)value;
        var ticks = unit switch
        {
            1 => (Int128)count * ReadTimeMillisecondTicks,
            ReadValue2 => (Int128)count * ReadTimeMicrosecondTicks,
            _ => count % ReadTimeTickNanoseconds == 0 ? count / ReadTimeTickNanoseconds : throw new FormatException("TIME nanoseconds are finer than TimeOnly ticks."),
        };

        return ticks >= 0 && ticks < TimeSpan.TicksPerDay ? new TimeOnly((long)ticks) : throw new FormatException("TIME is outside one day.");
    }
}
