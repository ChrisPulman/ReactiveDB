// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Globalization;

namespace ReactiveDB;

/// <summary>Binds interval unit conversion before row enumeration.</summary>
internal static class SqlIntervalUnit
{
    /// <summary>Unit multipliers in month, day or microsecond domains.</summary>
    private static readonly FrozenDictionary<string, (int Domain, long Scale)> Units = new Dictionary<string, (int Domain, long Scale)>(StringComparer.OrdinalIgnoreCase)
    {
        ["YEAR"] = (0, 12),
        ["MONTH"] = (0, 1),
        ["WEEK"] = (1, 7),
        ["DAY"] = (1, 1),
        ["HOUR"] = (2, 3_600_000_000),
        ["MINUTE"] = (2, 60_000_000),
        ["SECOND"] = (2, 1_000_000),
        ["MILLISECOND"] = (2, 1_000),
        ["MICROSECOND"] = (2, 1),
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>Checks whether a trailing token names an interval unit.</summary>
    /// <param name="unit">Token.</param>
    /// <returns>Whether supported.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool Supports(string unit) => Units.ContainsKey(Singular(unit));

    /// <summary>Resolves a unit once.</summary>
    /// <param name="unit">Keyword.</param>
    /// <returns>Converter.</returns>
    /// <exception cref="FormatException">Unknown unit.</exception>
    internal static Func<object?, object?> Bind(string unit)
    {
        var singular = Singular(unit);
        if (!Units.TryGetValue(singular, out var info))
        {
            throw new FormatException("Unknown interval unit.");
        }

        var fractional = singular.Equals("SECOND", StringComparison.OrdinalIgnoreCase) || singular.Equals("MILLISECOND", StringComparison.OrdinalIgnoreCase);
        return value => value is null ? null : Convert(value, info.Domain, info.Scale, fractional);
    }

    /// <summary>Removes a plural suffix.</summary>
    /// <param name="unit">Keyword.</param>
    /// <returns>Singular spelling.</returns>
    private static string Singular(string unit) => unit.EndsWith('S') || unit.EndsWith('s') ? unit[..^1] : unit;

    /// <summary>Converts an interval quantity into independent calendar components.</summary>
    /// <param name="value">Quantity.</param>
    /// <param name="domain">Calendar component.</param>
    /// <param name="scale">Unit multiplier.</param>
    /// <param name="fractional">Preserve subunit decimals.</param>
    /// <returns>Interval.</returns>
    private static Interval Convert(object value, int domain, long scale, bool fractional)
    {
        var amount = value is Int128 wide ? checked((decimal)wide) : System.Convert.ToDecimal(value, CultureInfo.InvariantCulture);
        amount = fractional ? amount : decimal.Truncate(amount);
        var total = checked(amount * scale);
        return domain switch
        {
            0 => new(checked((int)total), 0, 0),
            1 => new(0, checked((int)total), 0),
            _ => new(0, 0, checked((long)total)),
        };
    }
}
