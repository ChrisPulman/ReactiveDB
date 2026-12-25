// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Code;

/// <summary>Proposals for a place in a statement.</summary>
/// <param name="Start">Place of the typed letters, from which the text is replaced.</param>
/// <param name="Prefix">Typed letters.</param>
/// <param name="Items">Proposals, the best one first.</param>
internal sealed record CompletionList(int Start, string Prefix, IReadOnlyList<CompletionItem> Items)
{
    /// <summary>Most proposals that are shown. Another letter finds the others.</summary>
    internal const int Maximum = 200;

    /// <summary>Quality of a name that does not match.</summary>
    private const int NoMatch = 3;

    /// <summary>Gets an empty list.</summary>
    internal static CompletionList Empty { get; } = new(0, string.Empty, []);

    /// <summary>Gets a value indicating whether a new name can stand here as well, so that no proposal is selected before the user chooses one.</summary>
    internal bool IsOptional { get; init; }

    /// <summary>Selects and sorts the proposals that match the typed letters.</summary>
    /// <param name="start">Place of the typed letters.</param>
    /// <param name="prefix">Typed letters without quotes.</param>
    /// <param name="items">Proposals.</param>
    /// <returns>The list.</returns>
    internal static CompletionList Create(int start, string prefix, List<CompletionItem> items)
    {
        var found = new List<(int Quality, int Length, CompletionItem Item)>();
        var known = new HashSet<(string Insert, CompletionKind Kind, string Detail)>();
        foreach (var item in items)
        {
            var quality = Quality(item.Text, prefix);
            if (quality != NoMatch && known.Add((item.Insert, item.Kind, item.Detail)))
            {
                found.Add((quality, prefix.Length == 0 ? 0 : item.Text.Length, item));
            }
        }

        found.Sort(Compare);
        var count = Math.Min(found.Count, Maximum);
        return new(start, prefix, found.GetRange(0, count).ConvertAll(static entry => entry.Item));
    }

    /// <summary>Compares two proposals.</summary>
    /// <param name="left">First proposal.</param>
    /// <param name="right">Second proposal.</param>
    /// <returns>The order.</returns>
    private static int Compare((int Quality, int Length, CompletionItem Item) left, (int Quality, int Length, CompletionItem Item) right)
    {
        var order = left.Quality.CompareTo(right.Quality);
        order = order == 0 ? left.Item.Order.CompareTo(right.Item.Order) : order;
        order = order == 0 ? left.Item.Kind.CompareTo(right.Item.Kind) : order;

        // The shortest name is the closest one to the typed letters, for example sum before substring.
        order = order == 0 ? left.Length.CompareTo(right.Length) : order;

        // List.Sort is not stable, so that equal names need an order too. The table that is found without its schema comes first.
        order = order == 0 ? StringComparer.OrdinalIgnoreCase.Compare(left.Item.Text, right.Item.Text) : order;
        return order == 0 ? left.Item.Insert.Length.CompareTo(right.Item.Insert.Length) : order;
    }

    /// <summary>Rates how a name matches typed letters.</summary>
    /// <param name="name">Name.</param>
    /// <param name="prefix">Letters.</param>
    /// <returns>0 for the start of the name, with or without its table, 1 for the start of one of its words, 2 for a part and 3 for no match.</returns>
    private static int Quality(string name, string prefix)
    {
        if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || name.AsSpan(name.LastIndexOf('.') + 1).StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }

        var index = name.IndexOf(prefix, StringComparison.OrdinalIgnoreCase);
        if (index < 0)
        {
            return NoMatch;
        }

        if (name[index - 1] is '_' or ' ')
        {
            return 1;
        }

        // A single letter is a part of almost every name.
        return prefix.Length == 1 ? NoMatch : 1 + 1;
    }
}
