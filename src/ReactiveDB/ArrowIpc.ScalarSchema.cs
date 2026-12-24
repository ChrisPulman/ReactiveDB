// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Arrow IPC scalar schema decoding.</summary>
public static partial class ArrowIpc
{
    /// <summary>Type union value for Null.</summary>
    private const byte NullType = 1;

    /// <summary>Type union value for Decimal.</summary>
    private const byte DecimalType = 7;

    /// <summary>Type union value for Interval.</summary>
    private const byte IntervalType = 11;

    /// <summary>Default Arrow decimal bit width.</summary>
    private const int DefaultDecimalBitWidth = 128;

    /// <summary>Reads decimal, interval and null type metadata.</summary>
    /// <param name="field">Field metadata.</param>
    /// <param name="name">Field name.</param>
    /// <param name="kind">Type union tag.</param>
    /// <returns>The scalar field descriptor.</returns>
    /// <exception cref="FormatException">Type metadata is absent or malformed.</exception>
    private static ArrowIpcField ReadScalarType(ArrowFlatTable field, string name, byte kind)
    {
        var table = field.ReadTable(FieldTypeField) ?? throw new FormatException($"Missing Arrow scalar type for '{name}'.");
        var nullable = field.ReadBool(FieldNullableField);
        if (kind == NullType)
        {
            return new(name, nullable, 0, false, false) { IsNullType = true };
        }

        if (kind == IntervalType)
        {
            var unit = table.ReadInt16(0);
            var width = unit switch
            {
                YearMonthIntervalUnit => sizeof(int),
                DayTimeIntervalUnit => sizeof(long),
                MonthDayNanosecondUnit => sizeof(long) + sizeof(long),
                _ => throw new FormatException($"Invalid Arrow interval unit for '{name}'."),
            };
            return new(name, nullable, width, true, false) { IntervalUnit = unit };
        }

        try
        {
            var decimalType = new ArrowDecimalType(table.ReadInt32(0), table.ReadInt32(1), table.ReadInt32(DecimalWidthSlot, DefaultDecimalBitWidth));
            return new(name, nullable, decimalType.BitWidth / BitsPerByte, true, false) { DecimalType = decimalType };
        }
        catch (ArgumentOutOfRangeException exception)
        {
            throw new FormatException($"Invalid Arrow decimal type for '{name}'.", exception);
        }
    }
}
