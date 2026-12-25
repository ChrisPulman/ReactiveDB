// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State;

/// <summary>Finds the known name that a misspelled one probably stands for.</summary>
internal static class NearestName
{
    /// <summary>Longest name compared. Longer ones are not typed by hand.</summary>
    private const int MaximumLength = 64;

    /// <summary>Characters for each allowed mistake.</summary>
    private const int CharactersPerMistake = 3;

    /// <summary>Letters that change places in one mistake.</summary>
    private const int Swapped = 2;

    /// <summary>Finds the closest name.</summary>
    /// <param name="name">Name that does not exist.</param>
    /// <param name="known">Names that exist.</param>
    /// <returns>The closest name, or null when none is similar.</returns>
    internal static string? Find(string name, IEnumerable<string> known)
    {
        if (name.Length is 0 or > MaximumLength)
        {
            return null;
        }

        string? nearest = null;
        var best = Math.Max(1, name.Length / CharactersPerMistake) + 1;
        foreach (var candidate in known)
        {
            if (Math.Abs(candidate.Length - name.Length) >= best || candidate.Length > MaximumLength || candidate == name)
            {
                continue;
            }

            var distance = Distance(name, candidate);
            if (distance >= best)
            {
                continue;
            }

            best = distance;
            nearest = candidate;
        }

        return nearest;
    }

    /// <summary>Counts the inserted, removed, replaced and swapped letters between two names, ignoring case.</summary>
    /// <param name="left">First name.</param>
    /// <param name="right">Second name.</param>
    /// <returns>Number of mistakes.</returns>
    private static int Distance(string left, string right)
    {
        const int width = MaximumLength + 1;
        Span<int> older = stackalloc int[width];
        Span<int> previous = stackalloc int[width];
        Span<int> current = stackalloc int[width];
        for (var column = 0; column <= right.Length; column++)
        {
            previous[column] = column;
        }

        for (var row = 1; row <= left.Length; row++)
        {
            current[0] = row;
            for (var column = 1; column <= right.Length; column++)
            {
                var cost = IsSame(left[row - 1], right[column - 1]) ? 0 : 1;
                current[column] = Math.Min(Math.Min(current[column - 1], previous[column]) + 1, previous[column - 1] + cost);
                if (cost == 1 && IsSwap(left, right, row, column))
                {
                    current[column] = Math.Min(current[column], older[column - Swapped] + 1);
                }
            }

            var reused = older;
            older = previous;
            previous = current;
            current = reused;
        }

        return previous[right.Length];
    }

    /// <summary>Recognizes two letters in the wrong order.</summary>
    /// <param name="left">First name.</param>
    /// <param name="right">Second name.</param>
    /// <param name="row">Letters read from the first name.</param>
    /// <param name="column">Letters read from the second name.</param>
    /// <returns>Whether the last two letters are swapped.</returns>
    private static bool IsSwap(string left, string right, int row, int column) =>
        row >= Swapped && column >= Swapped && IsSame(left[row - 1], right[column - Swapped]) && IsSame(left[row - Swapped], right[column - 1]);

    /// <summary>Compares letters without case.</summary>
    /// <param name="left">First letter.</param>
    /// <param name="right">Second letter.</param>
    /// <returns>Whether they are the same letter.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool IsSame(char left, char right) => char.ToUpperInvariant(left) == char.ToUpperInvariant(right);
}
