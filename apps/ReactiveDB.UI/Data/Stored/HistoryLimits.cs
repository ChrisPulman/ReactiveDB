// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Stored;

/// <summary>Keeps the history of scripts small.</summary>
internal static class HistoryLimits
{
    /// <summary>Most entries.</summary>
    internal const int Entries = 1000;

    /// <summary>Longest script that is kept.</summary>
    internal const int Length = 50_000;

    /// <summary>Most characters of all scripts together.</summary>
    internal const int Total = 2_000_000;

    /// <summary>Adds an entry before the others. Repeating a script replaces its last entry.</summary>
    /// <param name="entries">Entries, newest first.</param>
    /// <param name="entry">New entry.</param>
    /// <returns>The entries that are kept.</returns>
    internal static IReadOnlyList<HistoryEntry> Add(IReadOnlyList<HistoryEntry> entries, HistoryEntry entry)
    {
        if (entry.Sql.Length > Length)
        {
            return entries;
        }

        List<HistoryEntry> kept = [entry];
        long total = entry.Sql.Length;
        for (var index = 0; index < entries.Count && kept.Count < Entries; index++)
        {
            var other = entries[index];
            if (index == 0 && other.Sql == entry.Sql && other.Location == entry.Location)
            {
                continue;
            }

            total += other.Sql.Length;
            if (total > Total)
            {
                break;
            }

            kept.Add(other);
        }

        return kept;
    }
}
