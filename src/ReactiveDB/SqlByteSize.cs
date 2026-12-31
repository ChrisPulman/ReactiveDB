// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace ReactiveDB;

/// <summary>Formats byte counts using binary or decimal units.</summary>
internal static class SqlByteSize
{
    /// <summary>Number of bytes in each binary unit.</summary>
    private const int UnitSize = 1024;

    /// <summary>Number of bytes in each decimal unit.</summary>
    private const int DecimalUnitSize = 1000;

    /// <summary>Precision used for the fractional digit.</summary>
    private const int Tenths = 10;

    /// <summary>Binary unit suffixes in ascending order.</summary>
    private static readonly string[] Units = ["KiB", "MiB", "GiB", "TiB", "PiB"];

    /// <summary>Decimal unit suffixes in ascending order.</summary>
    private static readonly string[] DecimalUnits = ["kB", "MB", "GB", "TB", "PB", "EB"];

    /// <summary>Binds the byte-size functions.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="name">Uppercase function name.</param>
    /// <param name="args">Bound arguments.</param>
    /// <returns>Bound function or null.</returns>
    /// <exception cref="FormatException">The argument count is invalid.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (name == "PRINTF")
        {
            return SqlPrintf.Bind(args);
        }

        if (name == "FORMAT")
        {
            return SqlStringFormat.Bind(args);
        }

        if (name is not ("FORMAT_BYTES" or "FORMATREADABLESIZE" or "PG_SIZE_PRETTY" or "FORMATREADABLEDECIMALSIZE" or "PARSE_FORMATTED_BYTES"))
        {
            return null;
        }

        if (args.Count != 1)
        {
            throw new FormatException($"{name} requires one argument.");
        }

        if (name == "PARSE_FORMATTED_BYTES")
        {
            return row => args[0](row) is { } input ? SqlParseFormattedBytes.Parse(input) : null;
        }

        return Formatter(name, args[0]);
    }

    /// <summary>Binds a nullable formatter in the requested unit system.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="name">Normalized formatter name.</param>
    /// <param name="read">Byte-count operand.</param>
    /// <returns>Bound formatter.</returns>
    private static Func<T, object?> Formatter<T>(string name, Func<T, object?> read)
    {
        var (radix, units) = name == "FORMATREADABLEDECIMALSIZE" ? (DecimalUnitSize, DecimalUnits) : (UnitSize, Units);
        return row => read(row) is { } value ? Format(value, radix, units) : null;
    }

    /// <summary>Retains the narrow path for ordinary counts and formats extended integers without conversion loss.</summary>
    /// <param name="value">Byte count.</param>
    /// <param name="radix">Ratio between adjacent units.</param>
    /// <param name="units">Unit names.</param>
    /// <returns>Truncated size with a unit suffix.</returns>
    /// <exception cref="FormatException">The value is not a number or numeric text.</exception>
    private static string Format(object value, int radix, string[] units)
    {
        if (value is not (BigInteger or Int128 or UInt128 or ulong))
        {
            if (Type.GetTypeCode(value.GetType()) is TypeCode.Object or TypeCode.DateTime)
            {
                throw new FormatException("A byte count requires a number.");
            }

            return Format(Convert.ToInt64(value, CultureInfo.InvariantCulture), radix, units);
        }

        var integer = SqlBigNumber.Integer(value);
        if (integer >= long.MinValue && integer <= long.MaxValue)
        {
            return Format((long)integer, radix, units);
        }

        var unit = units.Length - 1;
        var divisor = BigInteger.Pow(radix, units.Length);
        var tenths = BigInteger.Abs(integer) * Tenths / divisor;
        var whole = BigInteger.DivRem(tenths, Tenths, out var fraction);
        return string.Create(CultureInfo.InvariantCulture, $"{(integer.Sign < 0 ? "-" : string.Empty)}{whole}.{fraction} {units[unit]}");
    }

    /// <summary>Formats a signed byte count without overflowing at the minimum value.</summary>
    /// <param name="value">Byte count.</param>
    /// <param name="radix">Ratio between adjacent units.</param>
    /// <param name="units">Suffixes for scaled byte counts.</param>
    /// <returns>Human-readable size.</returns>
    private static string Format(long value, int radix, string[] units)
    {
        var magnitude = Math.Abs((decimal)value);
        if (magnitude < radix)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{value} {(magnitude == 1 ? "byte" : "bytes")}");
        }

        var unit = 0;
        magnitude /= radix;
        while (magnitude >= radix && unit < units.Length - 1)
        {
            magnitude /= radix;
            unit++;
        }

        var tenths = decimal.Truncate(magnitude * Tenths) / Tenths;
        return string.Create(CultureInfo.InvariantCulture, $"{(value < 0 ? "-" : string.Empty)}{tenths:F1} {units[unit]}");
    }
}
