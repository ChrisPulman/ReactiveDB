// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace ReactiveDB.UI.Data;

/// <summary>Decodes the binary form of PostgreSQL values that .NET types cannot hold.</summary>
internal static class PostgreSqlBinary
{
    /// <summary>Decimal digits in one stored digit.</summary>
    private const int DigitWidth = 4;

    /// <summary>Position of the sign in a number.</summary>
    private const int SignOffset = 4;

    /// <summary>Position of the number of fraction digits in a number.</summary>
    private const int ScaleOffset = 6;

    /// <summary>Position of the digits in a number.</summary>
    private const int DigitOffset = 8;

    /// <summary>Sign of a negative number.</summary>
    private const ushort NegativeSign = 0x4000;

    /// <summary>Sign of a value that is not a number.</summary>
    private const ushort NotNumberSign = 0xC000;

    /// <summary>Sign of positive infinity.</summary>
    private const ushort InfinitySign = 0xD000;

    /// <summary>Sign of negative infinity.</summary>
    private const ushort NegativeInfinitySign = 0xF000;

    /// <summary>Position of the element type in an array.</summary>
    private const int ElementTypeOffset = 8;

    /// <summary>Position of the dimensions in an array.</summary>
    private const int DimensionOffset = 12;

    /// <summary>Bytes that describe one dimension.</summary>
    private const int DimensionSize = 8;

    /// <summary>Position of the days in an interval.</summary>
    private const int IntervalDays = 8;

    /// <summary>Position of the months in an interval.</summary>
    private const int IntervalMonths = 12;

    /// <summary>Decodes a single value.</summary>
    /// <param name="type">Type identifier from the server.</param>
    /// <param name="data">Binary value.</param>
    /// <returns>A CLR value or exact text, or null when the type is not supported.</returns>
    internal static object? Decode(uint type, ReadOnlySpan<byte> data) => (PostgreSqlType)type switch
    {
        PostgreSqlType.Numeric => Numeric(data),
        PostgreSqlType.Date => PostgreSqlTime.Date(BinaryPrimitives.ReadInt32BigEndian(data)),
        PostgreSqlType.Time => PostgreSqlTime.Clock(BinaryPrimitives.ReadInt64BigEndian(data)),
        PostgreSqlType.Timestamp => PostgreSqlTime.Timestamp(BinaryPrimitives.ReadInt64BigEndian(data), string.Empty),
        PostgreSqlType.Instant => PostgreSqlTime.Timestamp(BinaryPrimitives.ReadInt64BigEndian(data), "+00"),
        PostgreSqlType.Interval => PostgreSqlTime.Interval(
            BinaryPrimitives.ReadInt32BigEndian(data[IntervalMonths..]),
            BinaryPrimitives.ReadInt32BigEndian(data[IntervalDays..]),
            BinaryPrimitives.ReadInt64BigEndian(data)),
        _ => Ordinary((PostgreSqlType)type, data),
    };

    /// <summary>Decodes an array, which the provider refuses when an element is missing.</summary>
    /// <param name="data">Binary value.</param>
    /// <returns>The elements, nested for more than one dimension, or null when their type is not supported.</returns>
    internal static object?[]? Array(ReadOnlySpan<byte> data)
    {
        var dimensions = BinaryPrimitives.ReadInt32BigEndian(data);
        if (dimensions == 0)
        {
            return [];
        }

        var type = BinaryPrimitives.ReadUInt32BigEndian(data[ElementTypeOffset..]);
        var position = DimensionOffset + (dimensions * DimensionSize);
        return Enum.IsDefined((PostgreSqlType)type) ? Elements(type, data, dimensions, 0, ref position) : null;
    }

    /// <summary>Decodes a value of a type that .NET also has.</summary>
    /// <param name="type">Element type.</param>
    /// <param name="data">Binary value.</param>
    /// <returns>The CLR value, or null when the type is not supported.</returns>
    private static object? Ordinary(PostgreSqlType type, ReadOnlySpan<byte> data) => type switch
    {
        PostgreSqlType.Boolean => data[0] != 0,
        PostgreSqlType.Small => BinaryPrimitives.ReadInt16BigEndian(data),
        PostgreSqlType.Integer => BinaryPrimitives.ReadInt32BigEndian(data),
        PostgreSqlType.Long => BinaryPrimitives.ReadInt64BigEndian(data),
        PostgreSqlType.Single => BinaryPrimitives.ReadSingleBigEndian(data),
        PostgreSqlType.Double => BinaryPrimitives.ReadDoubleBigEndian(data),
        PostgreSqlType.Binary => data.ToArray(),
        PostgreSqlType.Identifier => new Guid(data, true),
        PostgreSqlType.Text or PostgreSqlType.Varying or PostgreSqlType.Fixed or PostgreSqlType.Name or PostgreSqlType.Json => Encoding.UTF8.GetString(data),
        PostgreSqlType.BinaryJson => Encoding.UTF8.GetString(data[1..]),
        _ => null,
    };

    /// <summary>Decodes one dimension of an array.</summary>
    /// <param name="type">Element type.</param>
    /// <param name="data">Binary array.</param>
    /// <param name="dimensions">Number of dimensions.</param>
    /// <param name="dimension">Dimension to read.</param>
    /// <param name="position">Next unread byte.</param>
    /// <returns>The elements.</returns>
    private static object?[] Elements(uint type, ReadOnlySpan<byte> data, int dimensions, int dimension, ref int position)
    {
        var result = new object?[BinaryPrimitives.ReadInt32BigEndian(data[(DimensionOffset + (dimension * DimensionSize))..])];
        for (var index = 0; index < result.Length; index++)
        {
            if (dimension < dimensions - 1)
            {
                result[index] = Elements(type, data, dimensions, dimension + 1, ref position);
                continue;
            }

            var length = BinaryPrimitives.ReadInt32BigEndian(data[position..]);
            position += sizeof(int);
            if (length < 0)
            {
                continue;
            }

            result[index] = Decode(type, data.Slice(position, length));
            position += length;
        }

        return result;
    }

    /// <summary>Decodes a number of any size.</summary>
    /// <param name="data">Binary value.</param>
    /// <returns>An exact number when one holds it, otherwise text.</returns>
    private static object Numeric(ReadOnlySpan<byte> data) => BinaryPrimitives.ReadUInt16BigEndian(data[SignOffset..]) switch
    {
        NotNumberSign => "NaN",
        InfinitySign => "Infinity",
        NegativeInfinitySign => "-Infinity",
        NegativeSign => Number(data, "-"),
        _ => Number(data, string.Empty),
    };

    /// <summary>Decodes a finite number.</summary>
    /// <param name="data">Binary value.</param>
    /// <param name="sign">Text before the digits.</param>
    /// <returns>An exact number when one holds it, otherwise text.</returns>
    private static object Number(ReadOnlySpan<byte> data, string sign)
    {
        var weight = BinaryPrimitives.ReadInt16BigEndian(data[sizeof(ushort)..]);
        var scale = BinaryPrimitives.ReadUInt16BigEndian(data[ScaleOffset..]);
        var digits = data[DigitOffset..];
        var text = new StringBuilder();
        for (var power = Math.Max((int)weight, 0); power >= 0; power--)
        {
            AppendDigits(text, digits, weight - power);
        }

        var whole = text.ToString().TrimStart('0');
        _ = text.Clear();
        for (var power = -1; text.Length < scale; power--)
        {
            AppendDigits(text, digits, weight - power);
        }

        var number = $"{sign}{(whole.Length == 0 ? "0" : whole)}{(scale == 0 ? string.Empty : ".")}{text.ToString(0, scale)}";
        return ExactDecimal.TryParse(number, out var exact) ? exact : number;
    }

    /// <summary>Appends one stored digit, which holds four decimal digits.</summary>
    /// <param name="text">Destination.</param>
    /// <param name="digits">Stored digits.</param>
    /// <param name="index">Position of the digit. Digits outside the stored range are zero.</param>
    private static void AppendDigits(StringBuilder text, ReadOnlySpan<byte> digits, int index)
    {
        var isStored = index >= 0 && index < digits.Length / sizeof(ushort);
        var digit = isStored ? BinaryPrimitives.ReadUInt16BigEndian(digits[(index * sizeof(ushort))..]) : 0;
        _ = text.Append(digit.ToString(CultureInfo.InvariantCulture).PadLeft(DigitWidth, '0'));
    }
}
