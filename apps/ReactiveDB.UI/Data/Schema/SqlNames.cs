// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Quotes names, so that any stored name can be used.</summary>
/// <param name="Open">Opening quote.</param>
/// <param name="Close">Closing quote.</param>
internal sealed record SqlNames(char Open, char Close)
{
    /// <summary>Quotes one name.</summary>
    /// <param name="name">Exact name.</param>
    /// <returns>The SQL name.</returns>
    /// <exception cref="ArgumentException">The name is empty or contains a zero character.</exception>
    internal string Name(string name)
    {
        Require.That(!string.IsNullOrWhiteSpace(name), "Enter a name.");
        Require.That(!name.Contains('\0', StringComparison.Ordinal), "A name cannot contain a zero character.");
        return SqlName.Quote(name, Open, Close);
    }

    /// <summary>Qualifies a table, view, sequence or routine with its schema.</summary>
    /// <param name="item">Entry.</param>
    /// <returns>The SQL name.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string Relation(CatalogItem item) => Member(item, item.Name);

    /// <summary>Qualifies a name with the schema of an entry.</summary>
    /// <param name="item">Entry in the same schema.</param>
    /// <param name="name">Exact name.</param>
    /// <returns>The SQL name.</returns>
    internal string Member(CatalogItem item, string name) => string.IsNullOrEmpty(item.Schema) ? Name(name) : $"{Name(item.Schema)}.{Name(name)}";

    /// <summary>Names the table that owns an entry.</summary>
    /// <param name="item">Column, key, index or trigger.</param>
    /// <returns>The SQL name.</returns>
    /// <exception cref="ArgumentException">The entry does not name its table.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string Owner(CatalogItem item) => Member(item, Require.Text(item.Owner, $"The table of {item.Name} is unknown."));
}
