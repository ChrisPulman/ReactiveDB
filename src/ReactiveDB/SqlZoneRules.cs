// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;

namespace ReactiveDB;

/// <summary>Pinned, platform-independent named time zone rules compiled into the library.</summary>
/// <remarks>Each zone lists rule eras from the IANA time zone database. Instants before the first era fail instead of falling back to host data.</remarks>
internal sealed class SqlZoneRules
{
    /// <summary>IANA release whose rules the eras reproduce.</summary>
    internal const string Version = "2025b";

    /// <summary>Minutes in one hour.</summary>
    private const int Hour = 60;

    /// <summary>Nanoseconds in one minute.</summary>
    private const long Minute = SqlExtendedTemporal.NanosPerMinute;

    /// <summary>
    /// Pinned eras as <c>name=era;era</c>. An era is <c>year offset [start end]</c>, where offset is minutes east of UTC,
    /// and a transition is <c>month.sunday.minutes</c>: the month, the Sunday occurrence (5 is the last) and the wall-clock minutes in the prior offset.
    /// </summary>
    private static readonly string[] Data =
    [
        "UTC=-999999 0", "Etc/UTC=-999999 0", "GMT=-999999 0", "Etc/GMT=-999999 0", "Universal=-999999 0", "Zulu=-999999 0",
        UnitedStates("America/New_York", "1976", "-300"), UnitedStates("America/Toronto", "1976", "-300"), UnitedStates("America/Chicago", "1976", "-360"),
        UnitedStates("America/Denver", "1976", "-420"), UnitedStates("America/Los_Angeles", "1976", "-480"), UnitedStates("America/Vancouver", "1976", "-480"),
        UnitedStates("America/Anchorage", "1984", "-540"),
        Europe("Europe/London", "1996", "0", "60", "120"), Europe("Europe/Dublin", "1996", "0", "60", "120"), Europe("Europe/Lisbon", "1996", "0", "60", "120"),
        Europe("Europe/Paris", "1981", "60", "120", "180"), Europe("Europe/Berlin", "1981", "60", "120", "180"), Europe("Europe/Madrid", "1981", "60", "120", "180"),
        Europe("Europe/Rome", "1981", "60", "120", "180"), Europe("Europe/Amsterdam", "1981", "60", "120", "180"), Europe("Europe/Brussels", "1981", "60", "120", "180"),
        Europe("Europe/Vienna", "1981", "60", "120", "180"), Europe("Europe/Zurich", "1981", "60", "120", "180"), Europe("Europe/Stockholm", "1981", "60", "120", "180"),
        Europe("Europe/Warsaw", "1988", "60", "120", "180"), Europe("Europe/Athens", "1981", "120", "180", "240"), Europe("Europe/Helsinki", "1983", "120", "180", "240"),
        "Australia/Sydney=2008 600 10.1.120 4.1.180", "Australia/Melbourne=2008 600 10.1.120 4.1.180", "Australia/Adelaide=2008 570 10.1.120 4.1.180",
        "Pacific/Auckland=2008 720 9.5.120 4.1.180",
        "America/Phoenix=1968 -420", "Pacific/Honolulu=1947 -600", "America/Sao_Paulo=2020 -180", "Europe/Moscow=2015 180", "Europe/Istanbul=2017 180",
        "Asia/Kolkata=1946 330", "Asia/Calcutta=1946 330", "Asia/Tokyo=1952 540", "Asia/Seoul=1989 540", "Asia/Shanghai=1992 480", "Asia/Hong_Kong=1980 480",
        "Asia/Singapore=1982 480", "Asia/Taipei=1980 480", "Asia/Dubai=1921 240", "Asia/Karachi=2010 300", "Asia/Bangkok=1921 420", "Asia/Jakarta=1965 420",
        "Australia/Brisbane=1993 600", "Australia/Perth=2010 480", "Australia/Darwin=1945 570", "Africa/Johannesburg=1945 120", "Africa/Lagos=1920 60",
        "Africa/Nairobi=1960 180",
    ];

    /// <summary>Supported zones by identifier.</summary>
    private static readonly FrozenDictionary<string, SqlZoneRules> Zones = Create();

    /// <summary>Rule eras in ascending start year.</summary>
    private readonly Era[] _eras;

    /// <summary>Initializes a new instance of the <see cref="SqlZoneRules"/> class.</summary>
    /// <param name="eras">Rule eras in ascending start year.</param>
    private SqlZoneRules(params Era[] eras) => _eras = eras;

    /// <summary>Finds a pinned zone.</summary>
    /// <param name="name">IANA identifier, matched without regard to case.</param>
    /// <returns>Zone rules, or null when the zone is not pinned.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static SqlZoneRules? Find(string name) => Zones.GetValueOrDefault(name);

    /// <summary>Finds the offset in effect at an instant.</summary>
    /// <param name="utc">Epoch nanoseconds.</param>
    /// <returns>Offset east of UTC in nanoseconds, or null before the pinned data.</returns>
    internal long? UtcOffset(Int128 utc)
    {
        if (Locate(utc) is not { } era)
        {
            return null;
        }

        var standard = era.Standard * Minute;
        if (era.Rules is not { } rules)
        {
            return standard;
        }

        var daylight = standard + (Hour * Minute);
        var year = SqlGregorian.Fields((long)SqlExtendedTemporal.FloorDivide(utc + standard, SqlExtendedTemporal.NanosPerDay)).Year;
        var start = Local(year, rules.Start) - standard;
        var end = Local(year, rules.End) - daylight;
        var summer = start < end ? utc >= start && utc < end : utc < end || utc >= start;
        return summer ? daylight : standard;
    }

    /// <summary>Resolves a wall-clock time with the documented fold and gap rules.</summary>
    /// <param name="local">Local epoch nanoseconds.</param>
    /// <param name="gap">Whether the wall-clock time was skipped by a transition.</param>
    /// <returns>Offset east of UTC in nanoseconds, or null before the pinned data.</returns>
    /// <remarks>A repeated time uses the earlier standard occurrence. A skipped time uses the offset before the transition.</remarks>
    internal long? LocalOffset(Int128 local, out bool gap)
    {
        gap = false;
        if (Locate(local) is not { } era)
        {
            return null;
        }

        var standard = era.Standard * Minute;
        var daylight = standard + (Hour * Minute);
        if (UtcOffset(local - standard) == standard)
        {
            return standard;
        }

        gap = UtcOffset(local - daylight) != daylight;
        return gap ? standard : daylight;
    }

    /// <summary>Finds a transition's wall-clock time in a year.</summary>
    /// <param name="year">Astronomical year.</param>
    /// <param name="rule">Transition rule on a Sunday.</param>
    /// <returns>Local epoch nanoseconds.</returns>
    private static Int128 Local(long year, Transition rule)
    {
        const int week = 7;
        var first = SqlGregorian.Days(year, rule.Month, 1);
        var sunday = first + ((week - ((SqlIsoCalendar.MondayIndex(first) + 1) % week)) % week);
        var day = sunday + ((rule.Week - 1) * week);
        while (day >= first + SqlGregorian.DaysInMonth(year, rule.Month))
        {
            day -= week;
        }

        return ((Int128)day * SqlExtendedTemporal.NanosPerDay) + (rule.Minutes * Minute);
    }

    /// <summary>Builds the pinned zone table.</summary>
    /// <returns>Zones by identifier.</returns>
    private static FrozenDictionary<string, SqlZoneRules> Create()
    {
        var zones = new Dictionary<string, SqlZoneRules>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in Data)
        {
            var separator = line.IndexOf('=', StringComparison.Ordinal);
            zones.Add(line[..separator], new(Array.ConvertAll(line[(separator + 1)..].Split(';'), ParseEra)));
        }

        return zones.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Reads one era.</summary>
    /// <param name="text">Year, offset and optional transitions.</param>
    /// <returns>Era.</returns>
    private static Era ParseEra(string text)
    {
        const int withRules = 4;
        var parts = text.Split(' ');
        var rules = parts.Length == withRules ? (ParseTransition(parts[2]), ParseTransition(parts[3])) : ((Transition, Transition)?)null;
        return new(Number(parts[0]), (int)Number(parts[1]), rules);
    }

    /// <summary>Reads one transition.</summary>
    /// <param name="text">Month, Sunday occurrence and minutes.</param>
    /// <returns>Transition.</returns>
    private static Transition ParseTransition(string text)
    {
        var parts = text.Split('.');
        return new((int)Number(parts[0]), (int)Number(parts[1]), (int)Number(parts[2]));
    }

    /// <summary>Parses an invariant integer.</summary>
    /// <param name="text">Digits with an optional sign.</param>
    /// <returns>Value.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static long Number(string text) => long.Parse(text, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Formats a North American zone that followed each United States rule change.</summary>
    /// <param name="name">Zone identifier.</param>
    /// <param name="from">First covered year.</param>
    /// <param name="offset">Standard offset in minutes.</param>
    /// <returns>Data line.</returns>
    private static string UnitedStates(string name, string from, string offset) =>
        $"{name}={from} {offset} 4.5.120 10.5.120;1987 {offset} 4.1.120 10.5.120;2007 {offset} 3.2.120 11.1.120";

    /// <summary>Formats a European zone that changes at 01:00 UTC, ending in September until 1996 and in October since.</summary>
    /// <param name="name">Zone identifier.</param>
    /// <param name="from">First covered year.</param>
    /// <param name="offset">Standard offset in minutes.</param>
    /// <param name="start">Local standard minutes at 01:00 UTC.</param>
    /// <param name="end">Local daylight minutes at 01:00 UTC.</param>
    /// <returns>Data line.</returns>
    private static string Europe(string name, string from, string offset, string start, string end) =>
        $"{name}={from} {offset} 3.5.{start} 9.5.{end};1996 {offset} 3.5.{start} 10.5.{end}";

    /// <summary>Selects the era containing an instant by its UTC year.</summary>
    /// <param name="nanos">Epoch nanoseconds.</param>
    /// <returns>Era, or null before the first era.</returns>
    private Era? Locate(Int128 nanos)
    {
        var year = SqlGregorian.Fields((long)SqlExtendedTemporal.FloorDivide(nanos, SqlExtendedTemporal.NanosPerDay)).Year;
        Era? found = null;
        foreach (var era in _eras)
        {
            found = era.From <= year ? era : found;
        }

        return found;
    }

    /// <summary>A Sunday transition at a wall-clock time.</summary>
    /// <param name="Month">One-based month.</param>
    /// <param name="Week">Occurrence of Sunday in the month, where five means the last.</param>
    /// <param name="Minutes">Wall-clock minutes after midnight in the offset before the transition.</param>
    private readonly record struct Transition(int Month, int Week, int Minutes);

    /// <summary>Offsets and one-hour daylight saving rules from a starting year.</summary>
    /// <param name="From">First UTC year of the era.</param>
    /// <param name="Standard">Standard offset in minutes east of UTC.</param>
    /// <param name="Rules">Daylight saving start and end, or null for a fixed offset.</param>
    private readonly record struct Era(long From, int Standard, (Transition Start, Transition End)? Rules);
}
