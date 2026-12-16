// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Globalization;

namespace ReactiveDB;

/// <summary>Immutable counter state shared by snapshots.</summary>
/// <param name="Start">First generated value.</param>
/// <param name="Step">Signed increment.</param>
/// <param name="Minimum">Inclusive lower bound.</param>
/// <param name="Maximum">Inclusive upper bound.</param>
/// <param name="Cycle">Whether to wrap at the bounds.</param>
/// <param name="Current">Last generated value, if any.</param>
internal readonly record struct SqlSequence(long Start, long Step, long Minimum, long Maximum, bool Cycle, long? Current)
{
    /// <summary>Gets the shared initial catalog.</summary>
    internal static ImmutableDictionary<string, SqlSequence> Empty { get; } = ImmutableDictionary.Create<string, SqlSequence>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Parses unordered sequence options.</summary>
    /// <param name="options">Text after the sequence name.</param>
    /// <returns>An unused counter.</returns>
    /// <exception cref="FormatException">Invalid options or bounds.</exception>
    internal static SqlSequence Parse(string options)
    {
        var tokens = options.ToUpperInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        long? start = null;
        long? minimum = null;
        long? maximum = null;
        var step = 1L;
        var cycle = false;
        var index = 0;
        while (index < tokens.Length)
        {
            var negate = Take(tokens, ref index, "NO");
            if (index == tokens.Length || !seen.Add(tokens[index]))
            {
                throw new FormatException("Missing or duplicate sequence option.");
            }

            var option = tokens[index];
            index++;
            Apply(option, negate);
        }

        return Build(start, step, minimum, maximum, cycle);

        void Apply(string option, bool negate)
        {
            switch (option)
            {
                case "START" when !negate:
                {
                    _ = Take(tokens, ref index, "WITH");
                    start = Number(tokens, ref index);
                    break;
                }

                case "INCREMENT" when !negate:
                {
                    _ = Take(tokens, ref index, "BY");
                    step = Number(tokens, ref index);
                    break;
                }

                case "MINVALUE":
                {
                    minimum = negate ? null : Number(tokens, ref index);
                    break;
                }

                case "MAXVALUE":
                {
                    maximum = negate ? null : Number(tokens, ref index);
                    break;
                }

                case "CYCLE":
                {
                    cycle = !negate;
                    break;
                }

                default:
                {
                    throw new FormatException("Invalid sequence option.");
                }
            }
        }
    }

    /// <summary>Computes the next value without overflowing at either signed limit.</summary>
    /// <returns>Next generated integer.</returns>
    /// <exception cref="InvalidOperationException">The sequence is exhausted.</exception>
    internal long Next()
    {
        if (Current is not long value)
        {
            return Start;
        }

        var next = (Int128)value + Step;
        if (next >= Minimum && next <= Maximum)
        {
            return (long)next;
        }

        if (!Cycle)
        {
            throw new InvalidOperationException("Sequence exhausted.");
        }

        return Step > 0 ? Minimum : Maximum;
    }

    /// <summary>Consumes an optional keyword.</summary>
    /// <param name="tokens">Option tokens.</param>
    /// <param name="index">Current position.</param>
    /// <param name="word">Expected keyword.</param>
    /// <returns>Whether the keyword was consumed.</returns>
    private static bool Take(string[] tokens, ref int index, string word)
    {
        if (index == tokens.Length || tokens[index] != word)
        {
            return false;
        }

        index++;
        return true;
    }

    /// <summary>Reads a signed option value.</summary>
    /// <param name="tokens">Option tokens.</param>
    /// <param name="index">Current position.</param>
    /// <returns>Option value.</returns>
    /// <exception cref="FormatException">Missing or malformed number.</exception>
    private static long Number(string[] tokens, ref int index)
    {
        if (index == tokens.Length || !long.TryParse(tokens[index], CultureInfo.InvariantCulture, out var value))
        {
            throw new FormatException("Expected a signed 64-bit sequence option.");
        }

        index++;
        return value;
    }

    /// <summary>Applies sign-dependent defaults and validates bounds.</summary>
    /// <param name="start">Initial value.</param>
    /// <param name="step">Increment.</param>
    /// <param name="minimum">Lower bound.</param>
    /// <param name="maximum">Upper bound.</param>
    /// <param name="cycle">Wrap option.</param>
    /// <returns>Validated definition.</returns>
    /// <exception cref="FormatException">Invalid bounds.</exception>
    private static SqlSequence Build(long? start, long step, long? minimum, long? maximum, bool cycle)
    {
        var lower = minimum.GetValueOrDefault(step > 0 ? 1 : long.MinValue);
        var upper = maximum.GetValueOrDefault(step > 0 ? long.MaxValue : -1);
        var first = start.GetValueOrDefault(step > 0 ? lower : upper);
        if (step == 0)
        {
            throw new FormatException("A sequence increment cannot be zero.");
        }

        if (lower >= upper || first < lower || first > upper)
        {
            throw new FormatException("Invalid sequence increment, start or bounds.");
        }

        return new(first, step, lower, upper, cycle, null);
    }
}
