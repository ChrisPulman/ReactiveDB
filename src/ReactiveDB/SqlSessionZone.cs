// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Session time zone captured with the other settings of a statement.</summary>
/// <param name="Name">IANA identifier in its canonical spelling.</param>
/// <param name="Rules">Rules from the embedded database.</param>
/// <param name="OffsetSeconds">Offset east of UTC when the statement started.</param>
/// <remarks>
/// A missing zone means UTC. A UTC <see cref="DateTime"/>, such as the result of <c>now()</c>, is an instant.
/// Repeated and skipped local times follow <see cref="SqlZoneRules.LocalOffset"/>.
/// </remarks>
internal sealed record SqlSessionZone(string Name, SqlZoneRules Rules, int OffsetSeconds)
{
    /// <summary>Name of the default zone.</summary>
    internal const string Default = "UTC";

    /// <summary>Gets the zone of the current statement, or null for UTC.</summary>
    internal static SqlSessionZone? Active => SqlStatementLimits.Active.TimeZone;

    /// <summary>Validates a setting value.</summary>
    /// <param name="value">Requested zone name.</param>
    /// <returns>Zone, or null for the default.</returns>
    /// <exception cref="FormatException">The value does not name an embedded zone.</exception>
    internal static SqlSessionZone? Bind(string value)
    {
        if (SqlZoneRules.Canonical(value) is not { } name)
        {
            throw new FormatException($"TimeZone requires a time zone name from the IANA {SqlZoneRules.Version} database.");
        }

        return name == Default ? null : new(name, SqlZoneRules.Find(name)!, 0);
    }

    /// <summary>Selects the active zone only for finite instants.</summary>
    /// <param name="value">Scalar value.</param>
    /// <returns>Zone to apply, or null when the value keeps its own fields.</returns>
    internal static SqlSessionZone? For(object value) =>
        IsInstant(value) && value is not SqlExtendedTemporal { IsInfinite: true } ? Active : null;

    /// <summary>Renders an instant as session wall time and returns other values unchanged.</summary>
    /// <param name="value">Scalar value.</param>
    /// <returns>Unzoned value.</returns>
    internal static object Civil(object value) => For(value)?.Render(value) ?? value;

    /// <summary>Resolves session wall time to an instant.</summary>
    /// <param name="local">Local epoch nanoseconds.</param>
    /// <returns>UTC epoch nanoseconds.</returns>
    internal static Int128 Resolve(Int128 local) => Active is { } zone ? local - zone.Rules.LocalOffset(local, out _) : local;

    /// <summary>Moves a finite calendar value to the timeline of a cast target.</summary>
    /// <param name="value">Date or timestamp.</param>
    /// <param name="unit">Target unit.</param>
    /// <returns>Epoch nanoseconds on the target timeline.</returns>
    internal static Int128 Project(object value, SqlTemporalUnit unit)
    {
        var nanos = SqlExtendedTemporal.EpochNanoseconds(value);
        var instant = IsInstant(value);
        if (instant == (unit == SqlTemporalUnit.Instant))
        {
            return nanos;
        }

        return instant ? nanos + (Active?.Rules.UtcOffset(nanos) ?? 0) : Resolve(nanos);
    }

    /// <summary>Reads one offset field of an instant.</summary>
    /// <param name="unit">Offset field name.</param>
    /// <param name="value">Finite instant.</param>
    /// <returns>Signed field.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static object OffsetField(string unit, object value) =>
        SqlOffsetParts.Evaluate(unit, new(0, (int)((For(value)?.Offset(value) ?? 0) / SqlExtendedTemporal.NanosPerSecond)));

    /// <summary>Identifies values that denote an absolute instant.</summary>
    /// <param name="value">Scalar value.</param>
    /// <returns>Whether session wall time depends on the zone.</returns>
    internal static bool IsInstant(object value) => value is DateTime { Kind: DateTimeKind.Utc } || SqlExtendedTemporal.Aware(value);

    /// <summary>Converts a finite instant to wall time.</summary>
    /// <param name="value">Finite instant.</param>
    /// <returns>Unzoned timestamp.</returns>
    internal object Render(object value)
    {
        var local = SqlExtendedTemporal.EpochNanoseconds(value) + Offset(value);
        return value is NanosecondTimestamp ? new NanosecondTimestamp(local, false) : SqlExtendedTemporal.Finite(local, SqlTemporalUnit.Microsecond);
    }

    /// <summary>Finds the offset in effect at an instant.</summary>
    /// <param name="value">Finite instant.</param>
    /// <returns>Offset east of UTC in nanoseconds.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal long Offset(object value) => Rules.UtcOffset(SqlExtendedTemporal.EpochNanoseconds(value));

    /// <summary>Converts a truncated wall time back, keeping the offset of its source where that offset is still valid.</summary>
    /// <param name="boundary">Truncated wall time.</param>
    /// <param name="source">Instant that was truncated.</param>
    /// <returns>Instant in the representation of the source.</returns>
    internal object Restore(object boundary, object source)
    {
        var local = SqlExtendedTemporal.EpochNanoseconds(boundary);
        var offset = Offset(source);
        return Typed(Rules.UtcOffset(local - offset) == offset ? local - offset : Resolve(local), source);
    }

    /// <summary>Adds months and days on the session calendar, then elapsed microseconds.</summary>
    /// <param name="value">Finite instant.</param>
    /// <param name="interval">Offset to apply.</param>
    /// <param name="direction">One to add or minus one to subtract.</param>
    /// <returns>Instant in the representation of the source.</returns>
    internal object Shift(object value, Interval interval, int direction)
    {
        var nanos = SqlExtendedTemporal.EpochNanoseconds(value);
        if (interval.Months != 0 || interval.Days != 0)
        {
            nanos = Resolve(SqlCalendarMath.ShiftNanoseconds(nanos + Offset(value), new(interval.Months, interval.Days, 0), direction));
        }

        return Typed(SqlCalendarMath.ShiftNanoseconds(nanos, new(0, 0, interval.Microseconds), direction), value);
    }

    /// <summary>Formats an instant as ISO wall time with its offset.</summary>
    /// <param name="value">Finite instant.</param>
    /// <returns>Text that casts back to the same instant.</returns>
    internal string? Format(object value)
    {
        const string era = " BC";
        var text = SqlTemporal.Canonical(Render(value));
        if (value is DateTime)
        {
            return text;
        }

        var offset = OffsetText(value, true);
        return text!.EndsWith(era, StringComparison.Ordinal) ? $"{text[..^era.Length]}{offset}{era}" : text + offset;
    }

    /// <summary>Formats an instant for text functions, using the layout that they use in UTC.</summary>
    /// <param name="value">Finite instant.</param>
    /// <returns>Invariant text.</returns>
    internal string? Text(object value) => value is DateTime or DateTimeOffset && Render(value) is DateTime wall
        ? wall.ToString(CultureInfo.InvariantCulture) + (value is DateTime ? string.Empty : $" {OffsetText(value, true)}")
        : Format(value);

    /// <summary>Formats an instant for nested documents with seven fractional digits.</summary>
    /// <param name="value">Instant in the CLR range.</param>
    /// <returns>ISO text with an offset.</returns>
    internal string? RoundTrip(DateTimeOffset value) => Render(value) is DateTime wall
        ? wall.ToString("O", CultureInfo.InvariantCulture) + OffsetText(value, true)
        : Format(value);

    /// <summary>Formats the offset in effect at an instant.</summary>
    /// <param name="value">Finite instant.</param>
    /// <param name="minutes">Whether to write zero minutes.</param>
    /// <returns>Signed hours, followed by minutes and seconds when required.</returns>
    internal string OffsetText(object value, bool minutes)
    {
        var offset = Offset(value);
        var size = Math.Abs(offset);
        var text = string.Create(CultureInfo.InvariantCulture, $"{(offset < 0 ? '-' : '+')}{size / SqlExtendedTemporal.NanosPerHour:D2}");
        var minute = size % SqlExtendedTemporal.NanosPerHour / SqlExtendedTemporal.NanosPerMinute;
        var second = size % SqlExtendedTemporal.NanosPerMinute / SqlExtendedTemporal.NanosPerSecond;
        if (minutes || minute != 0 || second != 0)
        {
            text += string.Create(CultureInfo.InvariantCulture, $":{minute:D2}");
        }

        return second == 0 ? text : text + string.Create(CultureInfo.InvariantCulture, $":{second:D2}");
    }

    /// <summary>Boxes an instant in the representation of its source.</summary>
    /// <param name="nanos">UTC epoch nanoseconds.</param>
    /// <param name="source">Source instant.</param>
    /// <returns>Instant.</returns>
    private static object Typed(Int128 nanos, object source)
    {
        if (source is NanosecondTimestamp)
        {
            return new NanosecondTimestamp(nanos, true);
        }

        var result = SqlExtendedTemporal.Finite(nanos, source is DateTime ? SqlTemporalUnit.Microsecond : SqlTemporalUnit.Instant);
        return result is DateTime clock ? DateTime.SpecifyKind(clock, DateTimeKind.Utc) : result;
    }
}
