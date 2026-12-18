// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Formats byte counts using binary units.</summary>
internal static class SqlByteSize
{
    /// <summary>Number of bytes in each binary unit.</summary>
    private const int UnitSize = 1024;

    /// <summary>Precision used for the fractional digit.</summary>
    private const int Tenths = 10;

    /// <summary>Binary unit suffixes in ascending order.</summary>
    private static readonly string[] Units = ["KiB", "MiB", "GiB", "TiB", "PiB"];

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

        if (name is not ("FORMAT_BYTES" or "FORMATREADABLESIZE" or "PARSE_FORMATTED_BYTES"))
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

        return row => args[0](row) is { } value ? Format(Convert.ToInt64(value, CultureInfo.InvariantCulture)) : null;
    }

    /// <summary>Formats a signed byte count without overflowing at the minimum value.</summary>
    /// <param name="value">Byte count.</param>
    /// <returns>Human-readable size.</returns>
    private static string Format(long value)
    {
        var magnitude = Math.Abs((decimal)value);
        if (magnitude < UnitSize)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{value} {(magnitude == 1 ? "byte" : "bytes")}");
        }

        var unit = 0;
        magnitude /= UnitSize;
        while (magnitude >= UnitSize && unit < Units.Length - 1)
        {
            magnitude /= UnitSize;
            unit++;
        }

        var tenths = decimal.Truncate(magnitude * Tenths) / Tenths;
        return string.Create(CultureInfo.InvariantCulture, $"{(value < 0 ? "-" : string.Empty)}{tenths:F1} {Units[unit]}");
    }
}
