// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Converts between local calendar timestamps and absolute instants.</summary>
internal static class SqlTimezone
{
    /// <summary>Binds the two-argument timezone conversion.</summary>
    /// <typeparam name="T">Source row.</typeparam>
    /// <param name="args">Zone and timestamp readers.</param>
    /// <returns>Conversion reader.</returns>
    /// <exception cref="FormatException">Invalid arity.</exception>
    internal static Func<T, object?> Bind<T>(List<Func<T, object?>> args)
    {
        if (args.Count != 2)
        {
            throw new FormatException("TIMEZONE requires two arguments.");
        }

        return row => args[0](row) is { } zone && args[1](row) is { } value ? Convert(zone, value) : null;
    }

    /// <summary>Interprets wall time in a zone or renders an instant in a zone.</summary>
    /// <param name="zone">Named time zone.</param>
    /// <param name="value">Timestamp or instant.</param>
    /// <returns>UTC instant or unspecified local timestamp.</returns>
    /// <exception cref="FormatException">Unknown zone or unsupported operand.</exception>
    internal static object Convert(object zone, object value)
    {
        if (zone is not string name || SqlZoneRules.Find(name) is not { } rules)
        {
            throw new FormatException($"TIMEZONE requires a time zone name from the IANA {SqlZoneRules.Version} database.");
        }

        if (value is SqlExtendedTemporal { IsInfinite: true } infinity)
        {
            return new SqlExtendedTemporal(infinity.Count, infinity.IsAware ? SqlTemporalUnit.Microsecond : SqlTemporalUnit.Instant);
        }

        var nanos = SqlExtendedTemporal.EpochNanoseconds(value);
        var aware = SqlExtendedTemporal.Aware(value) || SqlSessionZone.For(value) is not null;
        var offset = aware ? rules.UtcOffset(nanos) : rules.LocalOffset(nanos, out _);
        return aware
            ? SqlExtendedTemporal.Finite(nanos + offset, SqlTemporalUnit.Microsecond)
            : SqlExtendedTemporal.Finite(nanos - offset, SqlTemporalUnit.Instant);
    }
}
