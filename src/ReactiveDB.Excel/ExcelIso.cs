// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Parses explicit ISO worksheet dates without local time zone conversion.</summary>
internal static class ExcelIso
{
    /// <summary>Local timestamp with optional fractional seconds.</summary>
    private const string Stamp = "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF";

    /// <summary>Parses a date or timestamp, preserving an explicit offset.</summary>
    /// <param name="text">ISO cell content.</param>
    /// <returns>A date, local wall time or offset timestamp.</returns>
    /// <exception cref="InvalidDataException">The ISO value is invalid.</exception>
    internal static object Parse(string text)
    {
        if (text.Contains("T24:", StringComparison.Ordinal))
        {
            throw new InvalidDataException("A worksheet clock must be earlier than midnight of the next day.");
        }

        var culture = CultureInfo.InvariantCulture;
        if (DateOnly.TryParseExact(text, "yyyy-MM-dd", culture, DateTimeStyles.None, out var date))
        {
            return date;
        }

        if (DateTime.TryParseExact(text, Stamp, culture, DateTimeStyles.None, out var timestamp))
        {
            return timestamp;
        }

        var format = text.EndsWith('Z') ? $"{Stamp}'Z'" : $"{Stamp}zzz";
        return DateTimeOffset.TryParseExact(text, format, culture, DateTimeStyles.AssumeUniversal, out var offset)
            ? offset
            : throw new InvalidDataException("Invalid ISO worksheet date.");
    }
}
