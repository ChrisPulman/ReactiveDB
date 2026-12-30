// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.PowerLoss;

/// <summary>Generates crash states from a block request log, after the style of CrashMonkey and ALICE.</summary>
/// <remarks>
/// For each flush window, the crash point is the end of the window, which carries the most acknowledgement obligations.
/// Every entry before the window's opening flush is durable. Completed FUA writes in the window are durable. Any subset of the other
/// in-flight writes may have reached the medium, in any order. States with fewer in-flight writes are covered by smaller subsets.
/// </remarks>
internal static class CrashStateGenerator
{
    /// <summary>Outcomes of the fair coin that decides whether an in-flight write persisted.</summary>
    private const int Coin = 2;

    /// <summary>Generates the bounded state set.</summary>
    /// <param name="entries">Recorded requests.</param>
    /// <param name="randomSubsets">Random subsets per window with at least two in-flight writes.</param>
    /// <param name="seed">Random seed.</param>
    /// <returns>Crash states in log order.</returns>
    internal static IReadOnlyList<CrashState> Generate(IReadOnlyList<LogEntry> entries, int randomSubsets, int seed)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var random = new SeededSequence(seed);
        var states = new List<CrashState>();
        var start = 0;
        var window = 0;
        while (start <= entries.Count)
        {
            var end = start;
            while (end < entries.Count && entries[end].Kind != LogKind.Flush)
            {
                end++;
            }

            // A final ACK can arrive after the last flush without another write.
            if (window == 0 || end > start || end == entries.Count)
            {
                AddWindow(states, entries, window, start, end, randomSubsets, random);
            }

            start = end + 1;
            window++;
        }

        return states;
    }

    /// <summary>Adds the states for one window.</summary>
    /// <param name="states">Destination.</param>
    /// <param name="entries">Recorded requests.</param>
    /// <param name="window">Window index.</param>
    /// <param name="start">First in-flight entry.</param>
    /// <param name="end">Closing flush index, or the log length.</param>
    /// <param name="randomSubsets">Random subsets for larger windows.</param>
    /// <param name="random">Seeded generator.</param>
    private static void AddWindow(List<CrashState> states, IReadOnlyList<LogEntry> entries, int window, int start, int end, int randomSubsets, SeededSequence random)
    {
        var forced = new List<int>();
        var optional = new List<int>();
        for (var index = start; index < end; index++)
        {
            (entries[index].Fua ? forced : optional).Add(index);
        }

        states.Add(new($"w{window}n", window, start, forced, end, "none"));
        if (optional.Count == 0)
        {
            return;
        }

        states.Add(new($"w{window}a", window, start, [.. forced, .. optional], end, "all"));
        if (optional.Count < Coin)
        {
            return;
        }

        for (var subset = 0; subset < randomSubsets; subset++)
        {
            var chosen = new List<int>(forced);
            foreach (var index in optional)
            {
                if (random.Next(0, Coin) == 1)
                {
                    chosen.Add(index);
                }
            }

            chosen.Sort();
            states.Add(new($"w{window}r{subset}", window, start, chosen, end, "random"));
        }
    }
}
