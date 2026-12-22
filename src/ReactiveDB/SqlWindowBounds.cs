// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Frame offsets relative to the current row or its peers.</summary>
/// <param name="Rows">Whether offsets count physical rows.</param>
/// <param name="Groups">Whether offsets count peer groups.</param>
/// <param name="Lower">Signed start offset.</param>
/// <param name="Upper">Signed end offset.</param>
/// <param name="Exclusion">First letter of a validated exclusion mode.</param>
internal readonly record struct SqlWindowBounds(bool Rows, bool Groups, long Lower, long Upper, char Exclusion = 'N')
{
    /// <summary>Frame suffix outside quoted literals.</summary>
    private static readonly Regex Clause = new(
        @"\A(?<prefix>(?:[^']|'(?:[^']|'')*')*?)(?:\A|\s+)(?<unit>ROWS|RANGE|GROUPS)\s+(?:(?:BETWEEN\s+(?<start>.+?\s+(?:PRECEDING|FOLLOWING|ROW))\s+AND\s+(?<end>.+?))|(?<single>CURRENT\s+ROW|.+?\s+(?:PRECEDING|FOLLOWING)))(?:\s+EXCLUDE\s+(?<exclude>CURRENT\s+ROW|GROUP|TIES|NO\s+OTHERS))?\z",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>One inclusive endpoint.</summary>
    private static readonly Regex Endpoint = new(
        @"\A(?:(?<current>CURRENT)\s+ROW|(?<amount>.+?)\s+(?<direction>PRECEDING|FOLLOWING))\z",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Gets the scalar expression for a variable lower edge.</summary>
    internal string? LowerExpression { get; private init; }

    /// <summary>Gets the scalar expression for a variable upper edge.</summary>
    internal string? UpperExpression { get; private init; }

    /// <summary>Gets a value indicating whether the frame uses key distances.</summary>
    internal bool NeedsKey => !Rows && !Groups && (HasDistance || LowerInterval.HasValue || UpperInterval.HasValue);

    /// <summary>Gets the calendar displacement at the leading edge.</summary>
    internal Interval? LowerInterval { get; private init; }

    /// <summary>Gets the calendar displacement at the trailing edge.</summary>
    internal Interval? UpperInterval { get; private init; }

    /// <summary>Gets a value indicating whether either boundary has a finite nonzero offset.</summary>
    private bool HasDistance => Lower is not (long.MinValue or 0) || Upper is not (long.MaxValue or 0);

    /// <summary>Separates a frame from its partitioning and ordering clauses.</summary>
    /// <param name="specification">Specification with the suffix removed on return.</param>
    /// <returns>Validated frame, defaulting to all rows through the current peer group.</returns>
    /// <exception cref="FormatException">Invalid endpoint ordering.</exception>
    internal static SqlWindowBounds Parse(ref string specification)
    {
        var match = Clause.Match(specification);
        if (!match.Success)
        {
            return new(false, false, long.MinValue, 0);
        }

        specification = match.Groups["prefix"].Value;
        var unit = match.Groups["unit"].Value.ToUpperInvariant();
        var groups = unit == "GROUPS";
        var single = match.Groups["single"];
        var start = ParseEndpoint(single.Success ? single.Value : match.Groups["start"].Value, unit == "RANGE", groups, out var lowerInterval, out var lowerExpression);
        Interval? upperInterval = null;
        string? upperExpression = null;
        var end = single.Success ? 0 : ParseEndpoint(match.Groups["end"].Value, unit == "RANGE", groups, out upperInterval, out upperExpression);
        if (start == long.MaxValue || end == long.MinValue || Math.Sign(start) > Math.Sign(end))
        {
            throw new FormatException("Invalid frame boundary order.");
        }

        var exclusion = match.Groups["exclude"];
        return new(unit == "ROWS", groups, start, end, exclusion.Success ? char.ToUpperInvariant(exclusion.ValueSpan[0]) : 'N')
        {
            LowerInterval = lowerInterval,
            UpperInterval = upperInterval,
            LowerExpression = lowerExpression,
            UpperExpression = upperExpression,
        };
    }

    /// <summary>Intersects the exclusion with the current frame.</summary>
    /// <param name="lower">Frame start.</param>
    /// <param name="upper">Frame end.</param>
    /// <param name="first">First peer.</param>
    /// <param name="after">Exclusive peer end.</param>
    /// <param name="position">Current position.</param>
    /// <returns>Excluded positions.</returns>
    internal SqlFrameGap Gap(int lower, int upper, int first, int after, int position)
    {
        if (Exclusion == 'N')
        {
            return new(upper, upper, -1);
        }

        var start = Math.Clamp(Exclusion == 'C' ? position : first, lower, upper);
        var end = Math.Clamp(Exclusion == 'C' ? position + 1 : after, lower, upper);
        var keep = Exclusion == 'T' && position >= start && position < end ? position : -1;
        return new(start, end, keep);
    }

    /// <summary>Clips inclusive endpoints to a half-open interval in the current partition.</summary>
    /// <param name="start">Partition start.</param>
    /// <param name="end">Exclusive partition end.</param>
    /// <param name="position">Sorted index.</param>
    /// <returns>Half-open frame.</returns>
    internal (int Lower, int Upper) ResolveRows(int start, int end, int position)
    {
        var lower = Lower == long.MinValue ? start : (int)Math.Clamp(position + Lower, start, end);
        var upper = Upper == long.MaxValue ? end : (int)Math.Clamp(position + Upper + 1, start, end);
        return (lower, Math.Max(lower, upper));
    }

    /// <summary>Distinguishes an interval keyword from an identifier with the same prefix.</summary>
    /// <param name="text">Endpoint syntax.</param>
    /// <returns>Whether a standalone interval keyword starts the endpoint.</returns>
    private static bool IsIntervalLiteral(string text)
    {
        const string keyword = "INTERVAL";
        return text.StartsWith(keyword, StringComparison.OrdinalIgnoreCase)
            && text.Length > keyword.Length
            && char.IsWhiteSpace(text[keyword.Length]);
    }

    /// <summary>Converts a frame endpoint to a signed displacement.</summary>
    /// <param name="text">Endpoint syntax.</param>
    /// <param name="range">Whether calendar offsets are permitted.</param>
    /// <param name="groups">Whether offsets count peer groups.</param>
    /// <param name="interval">Calendar displacement when specified.</param>
    /// <param name="expression">Per-row distance expression when present.</param>
    /// <returns>Displacement or unbounded sentinel.</returns>
    /// <exception cref="FormatException">Invalid or unsupported frame endpoint.</exception>
    private static long ParseEndpoint(string text, bool range, bool groups, out Interval? interval, out string? expression)
    {
        interval = null;
        expression = null;
        if (IsIntervalLiteral(text))
        {
            var endpoint = SqlWindowInterval.Parse(text, range);
            interval = endpoint.Interval;
            return endpoint.Direction;
        }

        var match = Endpoint.Match(text);
        if (match.Groups["current"].Success)
        {
            return 0;
        }

        var amount = match.Groups["amount"].Value;
        var preceding = match.Groups["direction"].Value.Equals("PRECEDING", StringComparison.OrdinalIgnoreCase);
        if (amount.Equals("UNBOUNDED", StringComparison.OrdinalIgnoreCase))
        {
            return preceding ? long.MinValue : long.MaxValue;
        }

        if (amount.Length != 0 && amount.AsSpan().ContainsAnyExceptInRange('0', '9'))
        {
            expression = amount;
            return preceding ? -1 : 1;
        }

        return FixedDistance(amount, groups, preceding);
    }

    /// <summary>Validates a literal integer distance.</summary>
    /// <param name="amount">Digits of a nonnegative displacement.</param>
    /// <param name="groups">Whether to saturate large peer offsets.</param>
    /// <param name="preceding">Whether the displacement is negative.</param>
    /// <returns>Signed displacement.</returns>
    /// <exception cref="FormatException">Out-of-domain displacement.</exception>
    private static long FixedDistance(string amount, bool groups, bool preceding)
    {
        if (!long.TryParse(amount, NumberStyles.None, CultureInfo.InvariantCulture, out var offset) || (!groups && offset > int.MaxValue))
        {
            throw new FormatException("Expected CURRENT ROW, an unbounded endpoint or a nonnegative frame offset.");
        }

        offset = Math.Min(offset, int.MaxValue);
        return preceding ? -offset : offset;
    }
}
