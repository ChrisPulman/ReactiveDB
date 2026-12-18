// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;

namespace ReactiveDB;

/// <summary>Extracts local clock and signed offset components without normalizing to UTC.</summary>
internal static class SqlOffsetParts
{
    /// <summary>Immutable case-insensitive component readers.</summary>
    private static readonly FrozenDictionary<string, Func<TimeWithOffset, object>> Fields = Create();

    /// <summary>Recognizes signed offset fields.</summary>
    /// <param name="unit">Field name.</param>
    /// <returns>Whether the name denotes an offset component.</returns>
    internal static bool Contains(string unit) => unit.Equals("timezone", StringComparison.OrdinalIgnoreCase)
        || unit.Equals("timezone_hour", StringComparison.OrdinalIgnoreCase)
        || unit.Equals("timezone_minute", StringComparison.OrdinalIgnoreCase);

    /// <summary>Extracts a supported offset clock component.</summary>
    /// <param name="unit">Field name or clock alias.</param>
    /// <param name="value">Offset clock.</param>
    /// <returns>Integer component, or floating point local epoch seconds.</returns>
    /// <exception cref="FormatException">The field is unavailable for offset clocks.</exception>
    internal static object Evaluate(string unit, TimeWithOffset value) => Fields.TryGetValue(unit, out var read)
        ? read(value)
        : throw new FormatException("Unsupported time with offset field.");

    /// <summary>Creates shared readers for equivalent clock aliases.</summary>
    /// <returns>The immutable field map.</returns>
    private static FrozenDictionary<string, Func<TimeWithOffset, object>> Create()
    {
        const int secondsPerMinute = 60;
        const int secondsPerHour = 3600;
        var fields = new Dictionary<string, Func<TimeWithOffset, object>>(StringComparer.OrdinalIgnoreCase);
        Register(static v => (long)v.OffsetSeconds, "timezone");
        Register(static v => (long)(v.OffsetSeconds / secondsPerHour), "timezone_hour");
        Register(static v => (long)(v.OffsetSeconds % secondsPerHour / secondsPerMinute), "timezone_minute");
        Register(static v => v.LocalMicroseconds / (double)TimeSpan.MicrosecondsPerSecond, "epoch");
        Register(static v => v.LocalMicroseconds / TimeSpan.MicrosecondsPerHour, "hour", "hours", "h", "hr", "hrs");
        Register(static v => v.LocalMicroseconds % TimeSpan.MicrosecondsPerHour / TimeSpan.MicrosecondsPerMinute, "minute", "minutes", "m", "min", "mins");
        Register(static v => v.LocalMicroseconds % TimeSpan.MicrosecondsPerMinute / TimeSpan.MicrosecondsPerSecond, "second", "seconds", "s", "sec", "secs");
        Register(static v => v.LocalMicroseconds % TimeSpan.MicrosecondsPerMinute / TimeSpan.MicrosecondsPerMillisecond, "millisecond", "milliseconds", "ms", "msec", "msecs", "msecond", "mseconds");
        Register(static v => v.LocalMicroseconds % TimeSpan.MicrosecondsPerMinute, "microsecond", "microseconds", "us", "usec", "usecs", "usecond", "useconds");
        return fields.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

        void Register(Func<TimeWithOffset, object> read, params ReadOnlySpan<string> names)
        {
            foreach (var name in names)
            {
                fields.Add(name, read);
            }
        }
    }
}
