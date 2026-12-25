// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Text typed into the search box, split at its last dot.</summary>
/// <param name="Owner">Lower-case text that the schema or table must contain, or an empty string.</param>
/// <param name="Text">Lower-case text that the name must contain.</param>
internal readonly record struct CatalogSearch(string Owner, string Text)
{
    /// <summary>Weight of the position of a match, which is larger than any length.</summary>
    private const long PositionWeight = 1L << 32;

    /// <summary>Prepares typed text for a comparison.</summary>
    /// <param name="text">Typed text.</param>
    /// <returns>Lowercase text without surrounding spaces.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Normalize(string text) => text.Trim().ToLowerInvariant();

    /// <summary>Reads typed text.</summary>
    /// <param name="text">Typed text.</param>
    /// <returns>The search.</returns>
    internal static CatalogSearch Parse(string text)
    {
        var lower = Normalize(text);
        var dot = lower.LastIndexOf('.');
        if (dot <= 0)
        {
            return new(string.Empty, lower);
        }

        // Only the table matters when a schema precedes it.
        var owner = lower[..dot];
        return new(owner[(owner.LastIndexOf('.') + 1)..], lower[(dot + 1)..]);
    }

    /// <summary>Reports whether a name and its owner match.</summary>
    /// <param name="owner">Schema or table.</param>
    /// <param name="name">Entry name.</param>
    /// <returns>Whether both parts are found.</returns>
    internal bool Matches(string owner, string name) =>
        owner.Contains(Owner, StringComparison.OrdinalIgnoreCase) && name.Contains(Text, StringComparison.OrdinalIgnoreCase);

    /// <summary>Orders names that start with the text before others, and short names before long ones.</summary>
    /// <param name="name">Matching name.</param>
    /// <returns>A smaller number for a better match.</returns>
    internal long Rank(string name) => (name.IndexOf(Text, StringComparison.OrdinalIgnoreCase) * PositionWeight) + name.Length;

    /// <summary>Selects the best matches, tables before columns.</summary>
    /// <param name="relations">Matching tables and views, which this method sorts.</param>
    /// <param name="columns">Matching columns, which this method sorts.</param>
    /// <param name="limit">Most entries to return.</param>
    /// <returns>The first matches by position, length, name, table and schema.</returns>
    internal List<CatalogItem> Select(List<CatalogItem> relations, List<CatalogItem> columns, int limit)
    {
        var search = this;
        var found = new List<CatalogItem>(Math.Min(limit, relations.Count + columns.Count));
        foreach (var matches in (List<CatalogItem>[])[relations, columns])
        {
            matches.Sort((left, right) =>
            {
                var order = search.Rank(left.Name).CompareTo(search.Rank(right.Name));
                order = order != 0 ? order : CatalogOrder.Compare(left, right);
                order = order != 0 ? order : string.CompareOrdinal(left.Owner, right.Owner);
                return order != 0 ? order : string.CompareOrdinal(left.Schema, right.Schema);
            });
            found.AddRange(matches[..Math.Min(matches.Count, limit - found.Count)]);
        }

        return found;
    }
}
