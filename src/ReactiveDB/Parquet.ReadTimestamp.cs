// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reads timestamp annotated columns.</summary>
public static partial class Parquet
{
    /// <summary>Timestamp format constant 10.</summary>
    private const int TimestampNumber10 = 10;

    /// <summary>Timestamp format constant 100.</summary>
    private const int TimestampNumber100 = 100;

    /// <summary>The signed wide timestamp carrier width.</summary>
    private const int TimestampWideWidth = 12;

    /// <summary>The bit width of the low word.</summary>
    private const int TimestampLowBits = 64;

    /// <summary>Converts timestamp annotations to CLR timestamps while preserving wall-clock semantics.</summary>
    /// <param name="field">The column schema.</param>
    /// <param name="physical">The physical type.</param>
    /// <param name="values">The decoded values.</param>
    /// <returns>Whether a timestamp annotation was handled.</returns>
    /// <exception cref="FormatException">The annotation or timestamp is invalid.</exception>
    /// <exception cref="ArgumentNullException">An input is null.</exception>
    internal static bool ReadConvertTimestamp(Dictionary<int, object> field, long physical, object?[] values)
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(values);
        var (unit, utc) = ReadTimestampAnnotation(field);

        if (unit == 0)
        {
            return false;
        }

        if (physical != ReadValue2 && (physical != ReadValue7 || !field.ContainsKey(ReadLogicalTypeField) || ReadNumber(field, ReadValue2) != TimestampWideWidth))
        {
            throw new FormatException("Timestamps require INT64 or modern twelve-byte fixed storage.");
        }

        ReadTimestampValues(values, unit, utc, physical);

        return true;
    }

    /// <summary>Parses the timestamp metadata.</summary>
    /// <param name="field">Column metadata.</param>
    /// <returns>Unit and UTC adjustment.</returns>
    /// <exception cref="FormatException">Metadata is malformed.</exception>
    private static (int Unit, bool Utc) ReadTimestampAnnotation(Dictionary<int, object> field)
    {
        var unit = 0;
        const bool utc = true;
        if (field.TryGetValue(ReadLogicalTypeField, out var logical))
        {
            var annotation = ReadStruct(logical);
            return annotation.TryGetValue(ReadValue8, out var timestampValue) ? ReadModernTimestamp(annotation, timestampValue) : (0, true);
        }

        if (field.ContainsKey(ReadValue6))
        {
            unit = ReadNumber(field, ReadValue6) switch { ReadDataOffsetField => 1, ReadLogicalTypeField => ReadValue2, _ => 0 };
        }

        return (unit, utc);
    }

    /// <summary>Converts a physical timestamp batch.</summary>
    /// <param name="values">Physical values.</param>
    /// <param name="unit">Time unit.</param>
    /// <param name="utc">Whether values represent UTC instants.</param>
    /// <param name="physical">The physical carrier.</param>
    /// <exception cref="FormatException">Values exceed supported bounds.</exception>
    private static void ReadTimestampValues(object?[] values, int unit, bool utc, long physical)
    {
        for (var index = 0; index < values.Length; index++)
        {
            if (values[index] is null)
            {
                continue;
            }

            var value = ReadTimestampInteger(values[index]!, physical);

            var delta = unit switch { 1 => value * TimeSpan.TicksPerMillisecond, ReadValue2 => value * TimestampNumber10, _ => value / TimestampNumber100 };
            var ticks = delta + DateTime.UnixEpoch.Ticks;
            if (ticks < DateTime.MinValue.Ticks || ticks > DateTime.MaxValue.Ticks)
            {
                throw new FormatException("Timestamp exceeds the supported calendar range.");
            }

            values[index] = new DateTime((long)ticks, utc ? DateTimeKind.Utc : DateTimeKind.Unspecified);
        }
    }

    /// <summary>Decodes the signed physical timestamp integer.</summary>
    /// <param name="value">The physical value.</param>
    /// <param name="physical">The physical carrier.</param>
    /// <returns>The signed unit count.</returns>
    /// <exception cref="FormatException">The value is malformed.</exception>
    private static Int128 ReadTimestampInteger(object value, long physical)
    {
        if (physical == ReadValue2 && value is long narrow)
        {
            return narrow;
        }

        if (physical == ReadValue7 && value is byte[] bytes && bytes.Length == TimestampWideWidth)
        {
            return ((Int128)System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(sizeof(long))) << TimestampLowBits)
                | System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(bytes);
        }

        throw new FormatException("Invalid timestamp value.");
    }

    /// <summary>Parses the modern timestamp union.</summary>
    /// <param name="annotation">Logical annotation union.</param>
    /// <param name="timestampValue">Timestamp structure.</param>
    /// <returns>Unit and UTC adjustment.</returns>
    /// <exception cref="FormatException">Metadata is malformed.</exception>
    private static (int Unit, bool Utc) ReadModernTimestamp(Dictionary<int, object> annotation, object timestampValue)
    {
        var unit = 0;
        var timestamp = ReadStruct(timestampValue);
        var units = ReadStruct(timestamp.GetValueOrDefault(ReadValue2));
        if (annotation.Count != 1 || timestamp.GetValueOrDefault(1) is not bool adjusted || units.Count != 1)
        {
            throw new FormatException("Invalid timestamp annotation.");
        }

        var utc = adjusted;
        foreach (var key in units.Keys)
        {
            unit = key;
        }

        if (unit is < 1 or > ReadValue3 || ReadStruct(units[unit]).Count != 0)
        {
            throw new FormatException("Invalid timestamp unit.");
        }

        return (unit, utc);
    }
}
