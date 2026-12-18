// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Validates constant calendar frame offsets without approximating months as days.</summary>
internal static class SqlWindowInterval
{
    /// <summary>Constant interval endpoint syntax.</summary>
    private static readonly Regex Endpoint = new(
        @"\AINTERVAL\s+(?<literal>'(?:[^']|'')*'(?:\s+[A-Z]+)?|\d+(?:\.\d+)?\s+[A-Z]+)\s+(?<direction>PRECEDING|FOLLOWING)\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Reads a nonnegative constant calendar displacement.</summary>
    /// <param name="text">Endpoint text.</param>
    /// <param name="range">Whether the enclosing frame uses key distances.</param>
    /// <returns>Calendar amount and signed direction.</returns>
    /// <exception cref="FormatException">Invalid endpoint or negative displacement.</exception>
    internal static (Interval Interval, long Direction) Parse(string text, bool range)
    {
        var match = Endpoint.Match(text);
        if (!range || !match.Success)
        {
            throw new FormatException("Calendar frame offsets require RANGE and a constant INTERVAL literal.");
        }

        var expression = new SqlExpression<object>($"INTERVAL {match.Groups["literal"].Value}", []);
        var interval = (Interval)expression.Bind()(new())!;
        if (interval.Magnitude < 0)
        {
            throw new FormatException("Calendar frame offsets must be nonnegative.");
        }

        var zero = interval.Months == 0 && interval.Days == 0 && interval.Microseconds == 0;
        var direction = match.Groups["direction"].Value.Equals("PRECEDING", StringComparison.OrdinalIgnoreCase) ? -1 : 1;
        return (interval, zero ? 0 : direction);
    }
}
