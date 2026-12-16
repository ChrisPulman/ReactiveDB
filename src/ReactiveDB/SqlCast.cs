// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Globalization;
using System.Numerics;

namespace ReactiveDB;

/// <summary>Resolves explicit SQL conversions before row enumeration.</summary>
internal static class SqlCast
{
    /// <summary>Default precision for a decimal without parameters.</summary>
    internal const int DefaultWidth = 18;

    /// <summary>Default fractional digits for a decimal without parameters.</summary>
    internal const int DefaultScale = 3;

    /// <summary>Largest precision whose entire domain fits in System.Decimal.</summary>
    private const int MaximumWidth = 28;

    /// <summary>Static conversion delegates and SQL aliases.</summary>
    private static readonly FrozenDictionary<string, Func<object, object?>> Conversions = CreateConversions();

    /// <summary>Binds a type name to an invariant conversion.</summary>
    /// <param name="name">Target type name.</param>
    /// <returns>Conversion returning null on failure.</returns>
    /// <exception cref="FormatException">Unsupported SQL type.</exception>
    internal static Func<object, object?> Resolve(string name) =>
        Conversions.TryGetValue(name, out var convert) ? convert : throw new FormatException($"Unsupported cast target '{name}'.");

    /// <summary>Rounds before checking the available integer digits.</summary>
    /// <param name="width">Total decimal digits.</param>
    /// <param name="scale">Fractional digits.</param>
    /// <returns>Fixed point converter.</returns>
    /// <exception cref="FormatException">Unsupported width or scale.</exception>
    internal static Func<object, object?> FixedPoint(int width, int scale)
    {
        if (width is < 1 or > MaximumWidth || scale > width)
        {
            throw new FormatException("Decimal precision must be 1 through 28 and scale cannot exceed precision.");
        }

        const decimal radix = 10M;
        var limit = 1M;
        for (var index = scale; index < width; index++)
        {
            limit *= radix;
        }

        var zero = new decimal(0, 0, 0, false, (byte)scale);
        return value =>
        {
            if (!Number(value, out var number))
            {
                return null;
            }

            var rounded = decimal.Round(number, scale, MidpointRounding.AwayFromZero);
            return decimal.Abs(rounded) < limit ? rounded + zero : null;
        };
    }

    /// <summary>Registers all aliases against statically referenced conversion routines.</summary>
    /// <returns>Case-insensitive lookup.</returns>
    private static FrozenDictionary<string, Func<object, object?>> CreateConversions()
    {
        var types = new Dictionary<string, Func<object, object?>>(StringComparer.OrdinalIgnoreCase);
        Register(Integer<sbyte>, "TINYINT", "INT1");
        Register(Integer<short>, "SMALLINT", "INT2", "INT16", "SHORT");
        Register(Integer<int>, "INTEGER", "INT", "INT4", "INT32", "SIGNED");
        Register(Integer<long>, "BIGINT", "INT8", "INT64", "LONG");
        Register(Integer<byte>, "UTINYINT", "UINT8");
        Register(Integer<ushort>, "USMALLINT", "UINT16");
        Register(Integer<uint>, "UINTEGER", "UINT32");
        Register(Integer<ulong>, "UBIGINT", "UINT64");
        Register(Floating<float>, "REAL", "FLOAT", "FLOAT4");
        Register(Floating<double>, "DOUBLE", "FLOAT8");
        Register(Truth, "BOOLEAN", "BOOL", "LOGICAL");
        Register(Format, "VARCHAR", "TEXT", "STRING", "CHAR", "BPCHAR");
        Register(SqlTemporal.Date, "DATE");
        Register(SqlTemporal.Time, "TIME");
        Register(SqlTemporal.Timestamp, "TIMESTAMP", "DATETIME");
        Register(Identifier, "UUID");
        return types.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

        void Register(Func<object, object?> convert, params ReadOnlySpan<string> aliases)
        {
            foreach (var alias in aliases)
            {
                types.Add(alias, convert);
            }
        }
    }

    /// <summary>Reads a universally unique identifier.</summary>
    /// <param name="value">Input scalar.</param>
    /// <returns>Identifier or null.</returns>
    private static object? Identifier(object value) => value switch
    {
        Guid => value,
        string text when Guid.TryParse(text, out var parsed) => parsed,
        _ => null,
    };

    /// <summary>Checks whether an input has a numeric or Boolean representation.</summary>
    /// <param name="value">Input scalar.</param>
    /// <returns>Whether invariant numeric conversion is supported.</returns>
    private static bool Convertible(object value) => value is bool || SqlComparison.IsNumber(value);

    /// <summary>Reads a finite number without throwing for invalid text or extreme floating point values.</summary>
    /// <param name="value">Input scalar.</param>
    /// <param name="number">Parsed decimal value.</param>
    /// <returns>Whether the value fits.</returns>
    private static bool Number(object value, out decimal number)
    {
        if (value is string text)
        {
            return decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number);
        }

        if (!Convertible(value))
        {
            number = default;
            return false;
        }

        if (value is double or float)
        {
            var real = Convert.ToDouble(value, CultureInfo.InvariantCulture);
            if (!(real > (double)decimal.MinValue && real < (double)decimal.MaxValue))
            {
                number = default;
                return false;
            }
        }

        number = Convert.ToDecimal(value, CultureInfo.InvariantCulture);
        return true;
    }

    /// <summary>Converts integral targets with type-specific midpoint rounding.</summary>
    /// <typeparam name="TNumber">Fixed-width integer target.</typeparam>
    /// <param name="value">Input scalar.</param>
    /// <returns>Boxed integer or null on conversion failure.</returns>
    private static object? Integer<TNumber>(object value)
        where TNumber : struct, IBinaryInteger<TNumber>, IMinMaxValue<TNumber>
    {
        if (value is TNumber)
        {
            return value;
        }

        if (value is string text && TNumber.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }

        if (value is double or float)
        {
            return RoundFloating<TNumber>(Convert.ToDouble(value, CultureInfo.InvariantCulture));
        }

        if (!Number(value, out var number))
        {
            return null;
        }

        var rounded = decimal.Round(number, MidpointRounding.AwayFromZero);
        return rounded < decimal.CreateChecked(TNumber.MinValue) || rounded > decimal.CreateChecked(TNumber.MaxValue)
            ? null
            : TNumber.CreateChecked(rounded);
    }

    /// <summary>Rounds floating-point inputs without losing significant integer bits to decimal conversion.</summary>
    /// <typeparam name="TNumber">Integral target.</typeparam>
    /// <param name="value">Floating-point input.</param>
    /// <returns>Nearest representable integer or null on overflow.</returns>
    private static object? RoundFloating<TNumber>(double value)
        where TNumber : struct, IBinaryInteger<TNumber>, IMinMaxValue<TNumber>
    {
        var whole = Int128.CreateSaturating(Math.Round(value));
        return double.IsNaN(value) || whole < Int128.CreateChecked(TNumber.MinValue) || whole > Int128.CreateChecked(TNumber.MaxValue)
            ? null
            : TNumber.CreateChecked(whole);
    }

    /// <summary>Parses a floating point value with an optional exponent.</summary>
    /// <typeparam name="TNumber">Floating point target.</typeparam>
    /// <param name="value">Input scalar.</param>
    /// <returns>Converted number or null on invalid text.</returns>
    private static object? Floating<TNumber>(object value)
        where TNumber : struct, IFloatingPointIeee754<TNumber>
    {
        if (value is string text)
        {
            return TNumber.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;
        }

        return Convertible(value) ? TNumber.CreateTruncating(Convert.ToDouble(value, CultureInfo.InvariantCulture)) : null;
    }

    /// <summary>Converts a Boolean or numeric input, or a recognized text spelling.</summary>
    /// <param name="value">Input scalar.</param>
    /// <returns>Shared Boolean result or null.</returns>
    private static object? Truth(object value)
    {
        if (value is not string text)
        {
            return Convertible(value) ? SqlComparison.Box(Convert.ToBoolean(value, CultureInfo.InvariantCulture)) : null;
        }

        var token = text.AsSpan().Trim();
        var result = token switch
        {
            "1" or "t" or "T" => true,
            "0" or "f" or "F" => false,
            _ => bool.TryParse(token, out var parsed) ? parsed : (bool?)null,
        };

        return SqlComparison.Box(result);
    }

    /// <summary>Formats Boolean values using SQL spelling.</summary>
    /// <param name="value">Input scalar.</param>
    /// <returns>Invariant text.</returns>
    private static string? Format(object value) => value switch
    {
        true => "true",
        false => "false",
        _ => SqlTemporal.Format(value),
    };
}
