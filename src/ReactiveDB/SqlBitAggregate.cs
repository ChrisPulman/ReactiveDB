// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reduces integral SQL values using bitwise operations.</summary>
internal sealed class SqlBitAggregate
{
    /// <summary>Short integer width.</summary>
    private const int ShortBits = 16;

    /// <summary>Standard integer width.</summary>
    private const int IntBits = 32;

    /// <summary>Long integer width.</summary>
    private const int LongBits = 64;

    /// <summary>Factor needed to widen equal signed and unsigned widths.</summary>
    private const int WidenFactor = 2;

    /// <summary>Current reduced value.</summary>
    private Int128 _value;

    /// <summary>Original or promoted numeric type.</summary>
    private object _sample;

    /// <summary>Initializes a new instance of the <see cref="SqlBitAggregate"/> class.</summary>
    /// <param name="value">First accepted integer.</param>
    internal SqlBitAggregate(object value)
    {
        _value = Integer(value);
        _sample = value;
    }

    /// <summary>Gets the final value in its promoted type.</summary>
    internal object Result => Box(_value, _sample);

    /// <summary>Recognizes supported operations.</summary>
    /// <param name="operation">Uppercase operation.</param>
    /// <returns>Whether the operation is a bit reduction.</returns>
    internal static bool Supports(string operation) => operation is "BIT_AND" or "BIT_OR" or "BIT_XOR";

    /// <summary>Identifies operations that require visiting series rows.</summary>
    /// <param name="operation">Uppercase operation.</param>
    /// <returns>Whether a scan is needed.</returns>
    internal static bool RequiresScan(string operation) => operation is "LIST" or "STRING_AGG" || Supports(operation);

    /// <summary>Adds a non-null integer to the current aggregate.</summary>
    /// <param name="value">New integer.</param>
    /// <param name="operation">Requested bit operation.</param>
    /// <exception cref="FormatException">An input is not integral.</exception>
    internal void Add(object value, string operation)
    {
        var right = Integer(value);
        _value = operation switch
        {
            "BIT_AND" => _value & right,
            "BIT_OR" => _value | right,
            _ => _value ^ right,
        };
        if (_sample.GetType() != value.GetType())
        {
            _sample = Promote(_value, _sample, value);
        }
    }

    /// <summary>Reads supported signed and unsigned integral values.</summary>
    /// <param name="value">Operand.</param>
    /// <returns>Wide integer value.</returns>
    /// <exception cref="FormatException">Unsupported input type.</exception>
    private static Int128 Integer(object value) => value switch
    {
        sbyte number => number,
        byte number => number,
        short number => number,
        ushort number => number,
        int number => number,
        uint number => number,
        long number => number,
        ulong number => number,
        Int128 number => number,
        _ => throw new FormatException("Bit aggregates require integer values."),
    };

    /// <summary>Preserves a homogeneous input width.</summary>
    /// <param name="value">Computed bits.</param>
    /// <param name="sample">Original numeric type.</param>
    /// <returns>Boxed numeric result.</returns>
    private static object Box(Int128 value, object sample) => sample switch
    {
        sbyte => (object)(sbyte)value,
        byte => (object)(byte)value,
        short => (object)(short)value,
        ushort => (object)(ushort)value,
        int => (object)(int)value,
        uint => (object)(uint)value,
        long => (object)(long)value,
        ulong => (object)(ulong)value,
        _ => value,
    };

    /// <summary>Widens heterogeneous integer values to a common representable type.</summary>
    /// <param name="value">Reduced bits.</param>
    /// <param name="first">First operand.</param>
    /// <param name="second">Second operand.</param>
    /// <returns>Promoted result.</returns>
    private static object Promote(Int128 value, object first, object second)
    {
        var a = Width(first);
        var b = Width(second);
        if (a < 0 && b < 0)
        {
            return Unsigned(value, Math.Max(-a, -b));
        }

        var signed = Math.Max(a, b);
        var unsigned = Math.Max(-a, -b);
        return Signed(value, signed > unsigned ? signed : unsigned * WidenFactor);
    }

    /// <summary>Returns signed widths as positive values and unsigned widths as negative values.</summary>
    /// <param name="value">Integral operand.</param>
    /// <returns>Signed width marker.</returns>
    private static int Width(object value)
    {
        const int byteBits = 8;
        const int wideBits = 128;
        return value switch
        {
            sbyte => byteBits,
            byte => -byteBits,
            short => ShortBits,
            ushort => -ShortBits,
            int => IntBits,
            uint => -IntBits,
            long => LongBits,
            ulong => -LongBits,
            _ => wideBits,
        };
    }

    /// <summary>Boxes a signed result using the common width.</summary>
    /// <param name="value">Reduced value.</param>
    /// <param name="width">Required bits.</param>
    /// <returns>Signed value.</returns>
    private static object Signed(Int128 value, int width) => width switch
    {
        <= ShortBits => (object)(short)value,
        <= IntBits => (object)(int)value,
        <= LongBits => (object)(long)value,
        _ => value,
    };

    /// <summary>Boxes an unsigned result using the common width.</summary>
    /// <param name="value">Reduced value.</param>
    /// <param name="width">Required bits.</param>
    /// <returns>Unsigned value.</returns>
    private static object Unsigned(Int128 value, int width) => width switch
    {
        <= ShortBits => (object)(ushort)value,
        <= IntBits => (object)(uint)value,
        _ => (ulong)value,
    };
}
