// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;

namespace ReactiveDB;

/// <summary>Named time zone rules from the IANA time zone database compiled into the library.</summary>
/// <remarks>
/// <c>Generated/IanaZones.generated.txt</c> is produced by <c>scripts/GenerateZoneData.cs</c>; the script documents its layout.
/// A zone has an offset before its first transition, every offset change in its history and, when it still observes daylight saving time,
/// two recurring rules that apply after its last listed transition. The host's time zone data is never consulted.
/// </remarks>
internal sealed class SqlZoneRules
{
    /// <summary>Manifest name of the embedded zone table.</summary>
    private const string Resource = "ReactiveDB.IanaZones";

    /// <summary>Seconds in one day.</summary>
    private const long SecondsPerDay = 86_400;

    /// <summary>Seconds in the 400-year Gregorian cycle, which repeats dates and weekdays.</summary>
    private const long Cycle = 146_097 * SecondsPerDay;

    /// <summary>Base of the transition deltas.</summary>
    private const int Radix = 36;

    /// <summary>Microseconds in one second.</summary>
    private const long MicrosecondsPerSecond = 1_000_000;

    /// <summary>Gets the full rules only when a query needs a zone lookup.</summary>
    private static readonly Lazy<Catalog> Table = new(Load);

    /// <summary>Counts lookups on this thread whose result another IANA release can change.</summary>
    [ThreadStatic]
    private static int _lookups;

    /// <summary>Transition instants in UTC seconds, ascending.</summary>
    private readonly long[] _times;

    /// <summary>Offsets in seconds that take effect at each transition.</summary>
    private readonly int[] _offsets;

    /// <summary>Offset in seconds before the first transition.</summary>
    private readonly int _initial;

    /// <summary>Offset states and their IANA display metadata.</summary>
    private readonly (int Offset, string Abbreviation, bool Daylight)[] _states;

    /// <summary>State indices at each transition.</summary>
    private readonly int[] _indices;

    /// <summary>Recurring rules after the last transition, in calendar order, or null when the last offset is permanent.</summary>
    private readonly Recurrence[]? _final;

    /// <summary>Initializes a new instance of the <see cref="SqlZoneRules"/> class.</summary>
    /// <param name="fields">Name, offsets, transitions and recurring rules of one table line.</param>
    private SqlZoneRules(string[] fields)
    {
        const int transitionField = 2;
        const int finalField = 3;
        var offsets = Array.ConvertAll(fields[1].Split(','), static text => (int)Number(text));
        var tokens = fields[transitionField].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        _initial = offsets[0];
        _times = new long[tokens.Length];
        _offsets = new int[tokens.Length];
        _indices = new int[tokens.Length];
        var display = fields[4].Split(';');
        _states = new (int, string, bool)[offsets.Length];
        for (var index = 0; index < offsets.Length; index++)
        {
            var parts = display[index].Split(',');
            _states[index] = (offsets[index], parts[0], parts[1] == "1");
        }

        var time = 0L;
        for (var index = 0; index < tokens.Length; index++)
        {
            var token = tokens[index];
            time += Base36(token.AsSpan(0, token.Length - 1));
            _times[index] = time;
            _offsets[index] = offsets[token[^1] - 'A'];
            _indices[index] = token[^1] - 'A';
        }

        _final = fields[finalField].Length == 0 ? null : Array.ConvertAll(fields[finalField].Split(';'), Recurrence.Parse);
    }

    /// <summary>Gets the IANA release compiled into the library, such as <c>2025b</c>.</summary>
    internal static string Version { get; } = ReadVersion();

    /// <summary>Gets the lookups of this thread. A synchronous evaluation that changes the value depends on the embedded release.</summary>
    internal static int Lookups => _lookups;

    /// <summary>Lists canonical zones and links in ordinal name order.</summary>
    /// <param name="utc">Captured statement instant in epoch nanoseconds.</param>
    /// <returns>Names, abbreviations, UTC offsets and daylight flags.</returns>
    internal static IEnumerable<object?[]> Names(Int128 utc)
    {
        foreach (var name in Table.Value.Names)
        {
            var state = Table.Value.Zones[name].Rules.Display(utc);
            yield return [name, state.Abbreviation, new Interval(0, 0, state.Offset * MicrosecondsPerSecond), state.Daylight];
        }
    }

    /// <summary>Finds a zone or link.</summary>
    /// <param name="name">IANA identifier, matched without regard to case.</param>
    /// <returns>Zone rules, or null for an unknown name.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static SqlZoneRules? Find(string name) => Track(Table.Value.Zones.GetValueOrDefault(name)?.Rules);

    /// <summary>Finds the canonical spelling of a zone or link.</summary>
    /// <param name="name">IANA identifier, matched without regard to case.</param>
    /// <returns>Listed identifier, or null for an unknown name.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string? Canonical(string name) =>
        Array.Find(Table.Value.Names, candidate => candidate.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Looks up an input field without allocating a zone name.</summary>
    /// <param name="name">Timezone identifier.</param>
    /// <returns>Rules or null for an unknown zone.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static SqlZoneRules? FindToken(ReadOnlySpan<char> name) =>
        Track(Table.Value.Zones.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(name, out var entry) ? entry.Rules : null);

    /// <summary>Finds the offset in effect at an instant.</summary>
    /// <param name="utc">Epoch nanoseconds.</param>
    /// <returns>Offset east of UTC in nanoseconds.</returns>
    internal long UtcOffset(Int128 utc) => Offset(SqlExtendedTemporal.FloorDivide(utc, SqlExtendedTemporal.NanosPerSecond)) * SqlExtendedTemporal.NanosPerSecond;

    /// <summary>Resolves a wall-clock time.</summary>
    /// <param name="local">Local epoch nanoseconds.</param>
    /// <param name="gap">Whether a transition skipped the wall-clock time.</param>
    /// <returns>Offset east of UTC in nanoseconds.</returns>
    /// <remarks>
    /// A repeated time takes the later occurrence, which is standard time when daylight saving time ends.
    /// A skipped time takes the offset before the transition, so it renders that much later.
    /// Offsets are sampled a day either side, so one transition per two days is assumed.
    /// </remarks>
    internal long LocalOffset(Int128 local, out bool gap)
    {
        var before = UtcOffset(local - SqlExtendedTemporal.NanosPerDay);
        var after = UtcOffset(local + SqlExtendedTemporal.NanosPerDay);
        var later = UtcOffset(local - after) == after;
        gap = !later && UtcOffset(local - before) != before;
        return later ? after : before;
    }

    /// <summary>Counts a result that depends on the release. A zone without transitions, such as UTC, has a fixed offset.</summary>
    /// <param name="rules">Found rules, or null for an unknown name, which another release can define.</param>
    /// <returns>The same rules.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static SqlZoneRules? Track(SqlZoneRules? rules)
    {
        if (rules?._times.Length != 0)
        {
            _lookups++;
        }

        return rules;
    }

    /// <summary>Reads only the manifest header for storage and release queries.</summary>
    /// <returns>The embedded IANA release.</returns>
    private static string ReadVersion()
    {
        using var stream = typeof(SqlZoneRules).Assembly.GetManifestResourceStream(Resource)!;
        using var reader = new StreamReader(stream);
        var header = reader.ReadLine()!;
        return header[..header.IndexOf(' ', StringComparison.Ordinal)];
    }

    /// <summary>Reads the embedded table.</summary>
    /// <returns>Zones by identifier, links sharing their target's entry.</returns>
    private static Catalog Load()
    {
        using var stream = typeof(SqlZoneRules).Assembly.GetManifestResourceStream(Resource)!;
        using var reader = new StreamReader(stream);
        var lines = reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var zones = new Dictionary<string, Entry>(lines.Length, StringComparer.OrdinalIgnoreCase);
        for (var index = 1; index < lines.Length; index++)
        {
            var fields = lines[index].Split('|');
            zones.Add(fields[0], fields.Length == 2 ? zones[fields[1]] : new(fields));
        }

        string[] names = [.. zones.Keys];
        Array.Sort(names, StringComparer.Ordinal);
        return new(zones.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase), names);
    }

    /// <summary>Parses an invariant integer.</summary>
    /// <param name="text">Digits with an optional sign.</param>
    /// <returns>Value.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static long Number(string text) => long.Parse(text, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Parses a signed lowercase base-36 number.</summary>
    /// <param name="text">Digits with an optional leading minus sign.</param>
    /// <returns>Value.</returns>
    private static long Base36(ReadOnlySpan<char> text)
    {
        const int letters = 10;
        var negative = text[0] == '-';
        var value = 0L;
        foreach (var digit in negative ? text[1..] : text)
        {
            value = (value * Radix) + (digit <= '9' ? digit - '0' : digit - 'a' + letters);
        }

        return negative ? -value : value;
    }

    /// <summary>Finds display metadata at one instant.</summary>
    /// <param name="utc">Epoch nanoseconds.</param>
    /// <returns>Offset and IANA display state.</returns>
    private (int Offset, string Abbreviation, bool Daylight) Display(Int128 utc)
    {
        var seconds = SqlExtendedTemporal.FloorDivide(utc, SqlExtendedTemporal.NanosPerSecond);
        if (_final is { } final && seconds >= _times[^1])
        {
            return _states[Recurrence.Resolve(final, _times[^1] + (long)((seconds - _times[^1]) % Cycle), true)];
        }

        var index = Array.BinarySearch(_times, (long)Int128.Clamp(seconds, long.MinValue, long.MaxValue));
        index = index < 0 ? ~index - 1 : index;
        return _states[index < 0 ? 0 : _indices[index]];
    }

    /// <summary>Finds the offset in effect at an instant.</summary>
    /// <param name="seconds">UTC epoch seconds.</param>
    /// <returns>Offset in seconds.</returns>
    private long Offset(Int128 seconds)
    {
        if (_final is { } final && seconds >= _times[^1])
        {
            // The recurring rules repeat every Gregorian cycle, so distant instants fold back to the first cycle after the last transition.
            return Recurrence.Resolve(final, _times[^1] + (long)((seconds - _times[^1]) % Cycle));
        }

        var index = Array.BinarySearch(_times, (long)Int128.Clamp(seconds, long.MinValue, long.MaxValue));
        index = index < 0 ? ~index - 1 : index;
        return index < 0 ? _initial : _offsets[index];
    }

    /// <summary>A yearly transition.</summary>
    /// <param name="Month">One-based month.</param>
    /// <param name="Day">Day of month, or 0 for the last day.</param>
    /// <param name="Direction">1 to move forward to <paramref name="Weekday"/>, -1 to move back, 0 to keep the day.</param>
    /// <param name="Weekday">Monday-based weekday.</param>
    /// <param name="Seconds">UTC seconds after midnight of the resolved day, which may fall outside that day.</param>
    /// <param name="Offset">Offset in seconds from the transition.</param>
    /// <param name="State">Display state index.</param>
    private readonly record struct Recurrence(int Month, int Day, int Direction, int Weekday, long Seconds, int Offset, int State)
    {
        /// <summary>Finds the offset in effect after the last listed transition.</summary>
        /// <param name="rules">Rules in calendar order.</param>
        /// <param name="seconds">UTC epoch seconds no earlier than the last listed transition.</param>
        /// <param name="display">Select the display state rather than the offset.</param>
        /// <returns>Offset of the latest rule at or before the instant.</returns>
        internal static int Resolve(Recurrence[] rules, long seconds, bool display = false)
        {
            var year = SqlGregorian.Fields((long)SqlExtendedTemporal.FloorDivide(seconds, SecondsPerDay)).Year;
            var offset = 0;
            for (var candidate = year - 1; candidate <= year + 1; candidate++)
            {
                foreach (var rule in rules)
                {
                    var value = display ? rule.State : rule.Offset;
                    offset = rule.At(candidate) <= seconds ? value : offset;
                }
            }

            return offset;
        }

        /// <summary>Reads one rule.</summary>
        /// <param name="text">Comma-separated fields.</param>
        /// <returns>Rule.</returns>
        internal static Recurrence Parse(string text)
        {
            const int weekday = 3;
            const int seconds = 4;
            const int offset = 5;
            var parts = Array.ConvertAll(text.Split(','), Number);
            return new((int)parts[0], (int)parts[1], (int)parts[2], (int)parts[weekday], parts[seconds], (int)parts[offset], (int)parts[offset + 1]);
        }

        /// <summary>Finds the transition instant in a year.</summary>
        /// <param name="year">Astronomical year.</param>
        /// <returns>UTC epoch seconds.</returns>
        private long At(long year)
        {
            const int week = 7;
            var first = SqlGregorian.Days(year, Month, 1);
            var anchor = first + (Day == 0 ? SqlGregorian.DaysInMonth(year, Month) : Day) - 1;
            var shift = (((Direction * (Weekday - SqlIsoCalendar.MondayIndex(anchor))) % week) + week) % week;
            return ((anchor + (Direction * shift)) * SecondsPerDay) + Seconds;
        }
    }

    /// <summary>A table line whose rules are parsed on first use.</summary>
    /// <param name="fields">Line fields.</param>
    private sealed class Entry(string[] fields)
    {
        /// <summary>Parsed rules, shared by every thread once set.</summary>
        private SqlZoneRules? _rules;

        /// <summary>Gets the zone rules.</summary>
        internal SqlZoneRules Rules => _rules ??= new(fields);
    }

    /// <summary>The loaded table.</summary>
    /// <param name="Zones">Zones and links by identifier.</param>
    /// <param name="Names">Names in ordinal order.</param>
    private sealed record Catalog(FrozenDictionary<string, Entry> Zones, string[] Names);
}
