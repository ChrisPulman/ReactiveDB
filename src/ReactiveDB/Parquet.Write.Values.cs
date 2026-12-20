// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Physical mapping of DECIMAL, TIME and TIMESTAMP leaves.</summary>
public static partial class Parquet
{
    /// <summary>Largest DECIMAL precision stored as INT32.</summary>
    private const int WriteInt32Digits = 9;

    /// <summary>Largest DECIMAL precision stored as INT64.</summary>
    private const int WriteInt64Digits = 18;

    /// <summary>DECIMAL converted and logical identifier.</summary>
    private const int WriteDecimalAnnotation = 5;

    /// <summary>TIMESTAMP_MILLIS converted type.</summary>
    private const int WriteTimestampMillis = 9;

    /// <summary>Nanoseconds per CLR tick.</summary>
    private const int WriteTickNanoseconds = 100;

    /// <summary>Nanoseconds per microsecond.</summary>
    private const int WriteMicrosecond = 1000;

    /// <summary>Nanoseconds per millisecond.</summary>
    private const int WriteMillisecond = 1_000_000;

    /// <summary>Maps a leaf field to its physical type, name and fixed width.</summary>
    /// <param name="field">Leaf field.</param>
    /// <returns>Physical type identifier, name and width.</returns>
    private static (int Id, string Name, int Width) WritePhysical(ParquetField field)
    {
        if (field.Kind == ParquetFieldKind.Scalar)
        {
            var (id, name) = WriteType(field.ClrType!);
            return (id, name, id == WriteValue7 ? Logical16 : 0);
        }

        var digits = field.Kind == ParquetFieldKind.Decimal ? field.Precision : 0;
        if (digits > WriteInt64Digits)
        {
            var width = 1;
            while (BigInteger.One << ((width * WriteValue8) - 1) < SqlExactDecimal.Power(digits))
            {
                width++;
            }

            return (WriteValue7, "FIXED_LEN_BYTE_ARRAY", width);
        }

        var narrow = digits is > 0 and <= WriteInt32Digits || (field.Kind == ParquetFieldKind.Time && field.Unit == ParquetTimeUnit.Milliseconds);
        return narrow ? (1, "INT32", 0) : (WriteValue2, "INT64", 0);
    }

    /// <summary>Writes one leaf schema element with its converted and logical annotations.</summary>
    /// <param name="field">Leaf field.</param>
    /// <param name="element">Schema element.</param>
    /// <param name="required">Whether the leaf is REQUIRED.</param>
    private static void WriteLeafElement(ParquetField field, WriteCompact element, bool required)
    {
        var physical = WritePhysical(field);
        element.Int(1, physical.Id);
        if (physical.Width != 0)
        {
            element.Int(WriteValue2, physical.Width);
        }

        element.Int(WriteValue3, required ? WriteRequired : 1);
        element.Binary(WriteValue4, field.Name);
        var logical = new WriteCompact();
        switch (field.Kind)
        {
            case ParquetFieldKind.Scalar:
            {
                if (field.ClrType == typeof(string))
                {
                    element.Int(WriteValue6, 0);
                }

                WriteLogicalAnnotation(element, field.ClrType!, field.FieldId);
                return;
            }

            case ParquetFieldKind.Decimal:
            {
                element.Int(WriteValue6, WriteDecimalAnnotation);
                element.Int(WriteValue7, field.Scale);
                element.Int(WriteValue8, field.Precision);
                var parameters = new WriteCompact();
                parameters.Int(1, field.Scale);
                parameters.Int(WriteValue2, field.Precision);
                logical.Struct(WriteDecimalAnnotation, parameters.Finish());
                break;
            }

            case ParquetFieldKind.Timestamp:
            {
                if (field.IsAdjustedToUtc && field.Unit != ParquetTimeUnit.Nanoseconds)
                {
                    element.Int(WriteValue6, WriteTimestampMillis + (int)field.Unit);
                }

                logical.Struct(WriteValue8, WriteTemporal(field.IsAdjustedToUtc, field.Unit));
                break;
            }

            default:
            {
                // Legacy readers require converted annotations even for local TIME values.
                if (field.Unit != ParquetTimeUnit.Nanoseconds)
                {
                    element.Int(WriteValue6, WriteValue7 + (int)field.Unit);
                }

                logical.Struct(WriteValue7, WriteTemporal(false, field.Unit));
                break;
            }
        }

        WriteFieldId(element, field.FieldId);
        element.Struct(Logical10, logical.Finish());
    }

    /// <summary>Encodes a TIME or TIMESTAMP logical annotation body.</summary>
    /// <param name="utc">Whether values are adjusted to UTC.</param>
    /// <param name="unit">Stored unit.</param>
    /// <returns>Compact structure bytes.</returns>
    private static byte[] WriteTemporal(bool utc, ParquetTimeUnit unit)
    {
        var units = new WriteCompact();
        units.Struct((int)unit + 1, [0]);
        var temporal = new WriteCompact();
        temporal.Bool(1, utc);
        temporal.Struct(WriteValue2, units.Finish());
        return temporal.Finish();
    }

    /// <summary>Validates and converts one nonnull leaf value.</summary>
    /// <param name="leaf">Leaf column.</param>
    /// <param name="value">Nonnull value.</param>
    /// <returns>Physical value.</returns>
    /// <exception cref="ArgumentException">The value does not match or fit the field.</exception>
    private static object WriteLeafValue(WriteLeaf leaf, object value)
    {
        var field = leaf.Field;
        if (field.Kind == ParquetFieldKind.Scalar)
        {
            return value.GetType() == field.ClrType ? WritePhysicalValue(value)! : throw WriteMismatch();
        }

        if (field.Kind == ParquetFieldKind.Decimal)
        {
            return WriteDecimal(field, leaf.Physical.Width, value);
        }

        if (field.Kind == ParquetFieldKind.Timestamp)
        {
            return WriteTimestamp(field, value);
        }

        var count = WriteTime(field.Unit, value);
        return field.Unit == ParquetTimeUnit.Milliseconds ? (object)(int)count : count;
    }

    /// <summary>Converts a wall-clock time to the column unit.</summary>
    /// <param name="unit">Stored unit.</param>
    /// <param name="value">Time value.</param>
    /// <returns>The count of units since midnight.</returns>
    /// <exception cref="ArgumentException">The value is not a TimeOnly or needs rounding.</exception>
    private static long WriteTime(ParquetTimeUnit unit, object value) =>
        value is TimeOnly time ? WriteUnits((Int128)time.Ticks * WriteTickNanoseconds, unit) : throw WriteMismatch();

    /// <summary>Rescales a decimal exactly and stores its unscaled integer.</summary>
    /// <param name="field">DECIMAL field.</param>
    /// <param name="width">Fixed width, or zero for integer storage.</param>
    /// <param name="value">CLR or SQL decimal.</param>
    /// <returns>INT32, INT64 or big-endian two's complement bytes.</returns>
    /// <exception cref="ArgumentException">The value is not a decimal, needs rounding or exceeds the precision.</exception>
    private static object WriteDecimal(ParquetField field, int width, object value)
    {
        if (value is not (decimal or ExactDecimal))
        {
            throw WriteMismatch();
        }

        var (coefficient, scale) = SqlExactDecimal.Parts(value);
        if (scale > field.Scale)
        {
            coefficient = BigInteger.DivRem(coefficient, SqlExactDecimal.Power(scale - field.Scale), out var remainder);
            if (!remainder.IsZero)
            {
                throw new ArgumentException("Decimal value has more fractional digits than the column scale.", "row");
            }
        }
        else
        {
            coefficient *= SqlExactDecimal.Power(field.Scale - scale);
        }

        if (BigInteger.Abs(coefficient) >= SqlExactDecimal.Power(field.Precision))
        {
            throw new ArgumentException("Decimal value exceeds the column precision.", "row");
        }

        if (width == 0)
        {
            return field.Precision <= WriteInt32Digits ? (object)(int)coefficient : (long)coefficient;
        }

        var bytes = new byte[width];
        bytes.AsSpan().Fill(coefficient.Sign < 0 ? byte.MaxValue : (byte)0);
        var significant = coefficient.ToByteArray(isUnsigned: false, isBigEndian: true);
        significant.CopyTo(bytes, width - significant.Length);
        return bytes;
    }

    /// <summary>Converts a DateTime, DateTimeOffset or nanosecond timestamp to the column unit.</summary>
    /// <param name="field">TIMESTAMP field.</param>
    /// <param name="value">Timestamp value.</param>
    /// <returns>INT64 count of units since the Unix epoch.</returns>
    /// <exception cref="ArgumentException">The clock, kind, precision or range does not fit the field.</exception>
    private static long WriteTimestamp(ParquetField field, object value)
    {
        var timestamp = value switch
        {
            DateTime date => NanosecondTimestamp.FromDateTime(date),
            DateTimeOffset instant => NanosecondTimestamp.FromDateTimeOffset(instant),
            NanosecondTimestamp exact => exact,
            _ => throw WriteMismatch(),
        };

        if (timestamp.IsAdjustedToUtc != field.IsAdjustedToUtc)
        {
            throw new ArgumentException("Timestamp clock does not match the column UTC adjustment.", "row");
        }

        return WriteUnits(timestamp.NanosecondsSinceUnixEpoch, field.Unit);
    }

    /// <summary>Divides nanoseconds exactly into the stored unit.</summary>
    /// <param name="nanoseconds">Signed nanoseconds.</param>
    /// <param name="unit">Stored unit.</param>
    /// <returns>The signed count of units.</returns>
    /// <exception cref="ArgumentException">The value needs rounding or exceeds INT64.</exception>
    private static long WriteUnits(Int128 nanoseconds, ParquetTimeUnit unit)
    {
        var (count, remainder) = Int128.DivRem(nanoseconds, unit switch
        {
            ParquetTimeUnit.Milliseconds => WriteMillisecond,
            ParquetTimeUnit.Microseconds => WriteMicrosecond,
            _ => 1,
        });

        if (remainder != 0)
        {
            throw new ArgumentException("Value is more precise than the column unit.", "row");
        }

        if (count < long.MinValue || count > long.MaxValue)
        {
            throw new ArgumentException("Value is outside the INT64 range of the column unit.", "row");
        }

        return (long)count;
    }
}
