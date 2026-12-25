// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Orders explorer entries by name in the same way for every source.</summary>
internal static class CatalogOrder
{
    /// <summary>Compares two entries by name, without regard to case unless they differ only by it.</summary>
    /// <param name="left">First entry.</param>
    /// <param name="right">Second entry.</param>
    /// <returns>The order.</returns>
    internal static int Compare(CatalogItem left, CatalogItem right)
    {
        var order = string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase);
        return order != 0 ? order : string.CompareOrdinal(left.Name, right.Name);
    }

    /// <summary>Compares two dependencies by reason, table and name, since servers return them in any order.</summary>
    /// <param name="left">First dependency.</param>
    /// <param name="right">Second dependency.</param>
    /// <returns>The order.</returns>
    internal static int Compare(DependentModel left, DependentModel right)
    {
        var order = left.Kind.CompareTo(right.Kind);
        order = order != 0 ? order : string.CompareOrdinal(left.Item.Schema, right.Item.Schema);
        order = order != 0 ? order : string.CompareOrdinal(left.Item.Owner, right.Item.Owner);
        order = order != 0 ? order : Compare(left.Item, right.Item);
        return order != 0 ? order : string.CompareOrdinal(left.Detail, right.Detail);
    }

    /// <summary>Compares two entries by schema and name.</summary>
    /// <param name="left">First entry.</param>
    /// <param name="right">Second entry.</param>
    /// <returns>The order.</returns>
    internal static int CompareAcrossSchemas(CatalogItem left, CatalogItem right)
    {
        var order = string.CompareOrdinal(left.Schema, right.Schema);
        return order != 0 ? order : Compare(left, right);
    }

    /// <summary>Reads and sorts entries.</summary>
    /// <param name="items">Entries in any order.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Entries ordered by name.</returns>
    internal static async ValueTask<List<CatalogItem>> SortAsync(IAsyncEnumerable<CatalogItem> items, CancellationToken cancellationToken)
    {
        var sorted = await items.ToListAsync(cancellationToken).ConfigureAwait(false);
        sorted.Sort(Compare);
        return sorted;
    }
}
