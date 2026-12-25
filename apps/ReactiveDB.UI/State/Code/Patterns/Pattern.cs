// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Code.Patterns;

/// <summary>A regular expression that reads every character once, so that no pattern can take very long.</summary>
/// <remarks>Alternatives are followed side by side. The first alternative and the longest or shortest repetition win, as in other tools.</remarks>
internal sealed class Pattern
{
    /// <summary>Characters read between two checks for a stop.</summary>
    private const int CheckMask = 0xFFFF;

    /// <summary>Characters whose acceptance as the first one is remembered.</summary>
    private const int KnownCharacters = 128;

    /// <summary>Compiled steps.</summary>
    private readonly PatternStep[] _steps;

    /// <summary>Offsets remembered for the groups.</summary>
    private readonly int _slots;

    /// <summary>Whether a match can start with a character, or null when a match can be empty.</summary>
    private readonly bool[]? _starts;

    /// <summary>Initializes a new instance of the <see cref="Pattern"/> class.</summary>
    /// <param name="steps">Compiled steps.</param>
    /// <param name="groups">Number of groups.</param>
    private Pattern(PatternStep[] steps, int groups)
    {
        _steps = steps;
        _slots = groups + groups + 1 + 1;
        _starts = Starts();
    }

    /// <summary>Compiles a regular expression.</summary>
    /// <param name="pattern">Expression.</param>
    /// <param name="ignoreCase">Whether capital and small letters are equal.</param>
    /// <returns>The compiled expression.</returns>
    /// <exception cref="FormatException">The expression is not complete or not supported.</exception>
    internal static Pattern Compile(string pattern, bool ignoreCase)
    {
        var parser = new PatternParser(pattern, ignoreCase);
        var steps = parser.Parse();
        return new(steps, parser.Groups);
    }

    /// <summary>Finds the next match.</summary>
    /// <param name="text">Text.</param>
    /// <param name="from">First offset where the match can start.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>Start and end of the match and of each group, with -1 for groups that were not used, or null.</returns>
    internal int[]? Match(string text, int from, CancellationToken cancellationToken)
    {
        var present = new PatternThreads(_steps);
        var next = new PatternThreads(_steps);
        int[]? found = null;
        for (var offset = from; offset <= text.Length; offset++)
        {
            if ((offset & CheckMask) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            if (found is null)
            {
                if (present.Count == 0)
                {
                    offset = Skip(text, offset);
                }

                present.Add(0, NewGroups(offset), text, offset);
            }
            else if (present.Count == 0)
            {
                break;
            }

            found = present.Advance(next, text, offset) ?? found;
            (present, next) = (next, present);
            next.Clear();
        }

        return found;
    }

    /// <summary>Creates the offsets of a match that starts at a place.</summary>
    /// <param name="start">Offset.</param>
    /// <returns>Offsets without groups.</returns>
    private int[] NewGroups(int start)
    {
        var groups = new int[_slots];
        Array.Fill(groups, -1);
        groups[0] = start;
        return groups;
    }

    /// <summary>Finds the next character that a match can start with.</summary>
    /// <param name="text">Text.</param>
    /// <param name="offset">First offset.</param>
    /// <returns>The offset, or the end of the text.</returns>
    private int Skip(string text, int offset)
    {
        if (_starts is not { } starts)
        {
            return offset;
        }

        while (offset < text.Length && text[offset] < KnownCharacters && !starts[text[offset]])
        {
            offset++;
        }

        return offset;
    }

    /// <summary>Finds the characters that a match can start with.</summary>
    /// <returns>One value for each basic character, or null when a match can start without one.</returns>
    private bool[]? Starts()
    {
        var threads = new PatternThreads(_steps);
        threads.AddEvery(0);
        var starts = new bool[KnownCharacters];
        foreach (var address in threads.Addresses)
        {
            if (_steps[address] is not { Operation: PatternOperation.Read, Set: { } set })
            {
                return null;
            }

            for (var character = 0; character < starts.Length; character++)
            {
                starts[character] |= set.Accepts((char)character);
            }
        }

        return starts;
    }
}
