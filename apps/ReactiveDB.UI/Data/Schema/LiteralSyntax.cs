// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>How a source spells values. Every function receives the declared column type, or null when it is unknown.</summary>
/// <param name="Text">Writes text.</param>
/// <param name="Boolean">Writes true or false.</param>
/// <param name="Binary">Writes bytes, given as hexadecimal digits.</param>
/// <param name="Exact">Writes the digits of an exact number.</param>
/// <param name="Real">Writes an approximate number, given also as its shortest digits.</param>
internal sealed record LiteralSyntax(
    Func<string, string?, string> Text,
    Func<bool, string?, string> Boolean,
    Func<string, string?, string> Binary,
    Func<string, string?, string> Exact,
    Func<double, string, string?, string> Real)
{
    /// <summary>Gets the writer of dates.</summary>
    internal required Func<DateOnly, string?, string> Date { get; init; }

    /// <summary>Gets the writer of times of day.</summary>
    internal required Func<TimeOnly, string?, string> Time { get; init; }

    /// <summary>Gets the writer of dates with a time.</summary>
    internal required Func<DateTime, string?, string> Timestamp { get; init; }

    /// <summary>Gets the writer of points in time.</summary>
    internal required Func<DateTimeOffset, string?, string> Instant { get; init; }

    /// <summary>Gets the writer of durations.</summary>
    internal required Func<TimeSpan, string?, string> Duration { get; init; }

    /// <summary>Gets the writer of unique identifiers.</summary>
    internal required Func<Guid, string?, string> Identifier { get; init; }

    /// <summary>Gets the writer of values that only this source has, which returns null for unknown ones.</summary>
    internal Func<object, string?, string?> Other { get; init; } = static (_, _) => null;
}
