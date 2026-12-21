// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Preserves exact temporal variant representations.</summary>
internal static class SqlVariantTemporal
{
    /// <summary>Gets the logical temporal category.</summary>
    /// <param name="value">Temporal value.</param>
    /// <returns>SQL type name.</returns>
    /// <exception cref="FormatException">Invalid unit.</exception>
    internal static string Category(SqlExtendedTemporal value) => value.Unit switch
    {
        SqlTemporalUnit.Date => "DATE",
        SqlTemporalUnit.Second => "TIMESTAMP_S",
        SqlTemporalUnit.Millisecond => "TIMESTAMP_MS",
        SqlTemporalUnit.Nanosecond => "TIMESTAMP_NS",
        SqlTemporalUnit.Instant => "TIMESTAMPTZ",
        SqlTemporalUnit.Microsecond => "TIMESTAMP",
        _ => throw new FormatException("Invalid temporal unit."),
    };

    /// <summary>Encodes exact temporal storage.</summary>
    /// <param name="value">Temporal value.</param>
    /// <returns>Tagged invariant payload.</returns>
    /// <exception cref="FormatException">Unsupported temporal value.</exception>
    internal static string Encode(object value) => value switch
    {
        SqlExtendedTemporal temporal => string.Create(CultureInfo.InvariantCulture, $"e:{(int)temporal.Unit}:{temporal.Count}"),
        NanosecondTimestamp timestamp => string.Create(CultureInfo.InvariantCulture, $"n:{timestamp.NanosecondsSinceUnixEpoch}"),
        _ => throw new FormatException("Unsupported temporal payload."),
    };

    /// <summary>Decodes and validates exact temporal storage.</summary>
    /// <param name="category">Logical category.</param>
    /// <param name="text">Tagged payload.</param>
    /// <returns>Original temporal representation.</returns>
    /// <exception cref="FormatException">Payload is invalid.</exception>
    internal static object Decode(string category, string text)
    {
        if (text.StartsWith("n:", StringComparison.Ordinal) && category is "TIMESTAMP_NS" or "TIMESTAMPTZ_NS")
        {
            return new NanosecondTimestamp(Int128.Parse(text.AsSpan("n:".Length), CultureInfo.InvariantCulture), category == "TIMESTAMPTZ_NS");
        }

        var parts = text.Split(':');
        if (parts.Length == 3 && parts[0] == "e" && int.TryParse(parts[1], CultureInfo.InvariantCulture, out var unit) && unit >= 0 && unit <= (int)SqlTemporalUnit.Instant)
        {
            var value = new SqlExtendedTemporal(long.Parse(parts[2], CultureInfo.InvariantCulture), (SqlTemporalUnit)unit);
            if (Category(value) == category)
            {
                return value;
            }
        }

        throw new FormatException("Invalid temporal variant payload.");
    }
}
