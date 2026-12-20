// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Portable flat Parquet serialization.</summary>
public static partial class Parquet
{
    /// <summary>Logical wire constant.</summary>
    private const int Logical10 = 10;

    /// <summary>Logical wire constant.</summary>
    private const int Logical14 = 14;

    /// <summary>Logical wire constant.</summary>
    private const int Logical64 = 64;

    /// <summary>Logical wire constant.</summary>
    private const int Logical13 = 13;

    /// <summary>Logical wire constant.</summary>
    private const int Logical32 = 32;

    /// <summary>Logical wire constant.</summary>
    private const int Logical11 = 11;

    /// <summary>Logical wire constant.</summary>
    private const int Logical16 = 16;

    /// <summary>Logical wire constant.</summary>
    private const int LogicalHex12 = 0x12;

    /// <summary>Logical wire constant.</summary>
    private const int LogicalHex11 = 0x11;

    /// <summary>Logical wire constant.</summary>
    private const int LogicalHex13 = 0x13;

    /// <summary>Supported physical INT32 CLR types.</summary>
    private static readonly Type[] WriteInt32Types = [typeof(int), typeof(sbyte), typeof(byte), typeof(short), typeof(ushort), typeof(uint), typeof(DateOnly)];

    /// <summary>Reusable integer annotations, kept private.</summary>
    private static readonly Dictionary<Type, (int Converted, byte[] Parameters)> WriteLogicalAnnotations = new()
    {
        [typeof(sbyte)] = (WriteValue15, [LogicalHex13, WriteValue8, LogicalHex11, 0]),
        [typeof(short)] = (WriteValue15 + 1, [LogicalHex13, Logical16, LogicalHex11, 0]),
        [typeof(byte)] = (Logical11, [LogicalHex13, WriteValue8, LogicalHex12, 0]),
        [typeof(ushort)] = (WriteValue12, [LogicalHex13, Logical16, LogicalHex12, 0]),
        [typeof(uint)] = (Logical13, [LogicalHex13, Logical32, LogicalHex12, 0]),
        [typeof(ulong)] = (Logical14, [LogicalHex13, Logical64, LogicalHex12, 0]),
    };

    /// <summary>Converts exact CLR values to their physical representation.</summary>
    /// <param name="value">Validated value.</param>
    /// <returns>Physical value.</returns>
    private static object? WritePhysicalValue(object? value) => value switch
    {
        Guid uuid => uuid.ToByteArray(true),
        byte[] binary => binary.AsSpan().ToArray(),
        sbyte number => (int)number,
        byte number => (int)number,
        short number => (int)number,
        ushort number => (int)number,
        uint number => unchecked((int)number),
        ulong number => unchecked((long)number),
        DateOnly date => date.DayNumber - DateOnly.FromDateTime(DateTime.UnixEpoch).DayNumber,
        _ => value,
    };

    /// <summary>Adds compatible logical and converted annotations.</summary>
    /// <param name="element">Schema element.</param>
    /// <param name="type">CLR type.</param>
    /// <param name="fieldId">Optional stable field identifier.</param>
    private static void WriteLogicalAnnotation(WriteCompact element, Type type, int? fieldId)
    {
        if (type != typeof(Guid) && type != typeof(DateOnly) && !WriteLogicalAnnotations.ContainsKey(type))
        {
            WriteFieldId(element, fieldId);
            return;
        }

        var logical = new WriteCompact();
        if (type == typeof(Guid))
        {
            logical.Struct(Logical14, [0]);
        }
        else if (type == typeof(DateOnly))
        {
            element.Int(WriteValue6, WriteValue6);
            logical.Struct(WriteValue6, [0]);
        }
        else
        {
            var annotation = WriteLogicalAnnotations[type];
            element.Int(WriteValue6, annotation.Converted);
            logical.Struct(Logical10, annotation.Parameters);
        }

        WriteFieldId(element, fieldId);
        element.Struct(Logical10, logical.Finish());
    }
}
