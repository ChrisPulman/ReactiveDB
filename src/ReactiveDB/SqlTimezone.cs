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
        if (zone is not string name || !TimeZoneInfo.TryFindSystemTimeZoneById(name, out var timezone))
        {
            throw new FormatException("TIMEZONE requires a recognized named time zone.");
        }

        if (value is SqlExtendedTemporal { IsInfinite: true } infinity)
        {
            return new SqlExtendedTemporal(infinity.Count, infinity.IsAware ? SqlTemporalUnit.Microsecond : SqlTemporalUnit.Instant);
        }

        if (timezone.Equals(TimeZoneInfo.Utc) && SqlExtendedTemporal.IsCalendar(value))
        {
            return SqlExtendedTemporal.Finite(
                SqlExtendedTemporal.EpochNanoseconds(value),
                SqlExtendedTemporal.Aware(value) ? SqlTemporalUnit.Microsecond : SqlTemporalUnit.Instant);
        }

        return value switch
        {
            DateTime timestamp => SqlExtendedTemporal.Finite(
                SqlExtendedTemporal.EpochNanoseconds(timestamp) - ((Int128)timezone.GetUtcOffset(DateTime.SpecifyKind(timestamp, DateTimeKind.Unspecified)).Ticks * SqlExtendedTemporal.NanosPerTick),
                SqlTemporalUnit.Instant),
            DateTimeOffset instant => SqlExtendedTemporal.Finite(
                SqlExtendedTemporal.EpochNanoseconds(instant) + ((Int128)timezone.GetUtcOffset(instant).Ticks * SqlExtendedTemporal.NanosPerTick),
                SqlTemporalUnit.Microsecond),
            _ => throw new FormatException("Named zone conversion requires a timestamp within the supported zone data range."),
        };
    }
}
