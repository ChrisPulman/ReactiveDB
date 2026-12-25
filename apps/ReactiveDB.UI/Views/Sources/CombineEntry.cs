// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Views.Sources;

/// <summary>A source, or one of its tables that can be combined with others.</summary>
/// <param name="source">Source.</param>
/// <param name="item">Table, or null for the source itself.</param>
internal sealed class CombineEntry(IDataSession source, CatalogItem? item)
{
    /// <summary>Gets the source.</summary>
    internal IDataSession Source { get; } = source;

    /// <summary>Gets the table, or null for the source itself.</summary>
    internal CatalogItem? Item { get; } = item;

    /// <summary>Gets or sets what is shown beside the name of the source, such as an error.</summary>
    internal string Remark { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether the table is selected.</summary>
    internal bool IsSelected { get; set; }

    /// <summary>Gets or sets the name in queries, or an empty string before the table is selected.</summary>
    internal string Name { get; set; } = string.Empty;

    /// <summary>Gets the name of the table in its source.</summary>
    internal string Title => (Item, Place) switch
    {
        ({ } item, { Length: > 0 } place) => $"{place}.{item.Name}",
        ({ } item, _) => item.Name,
        _ => Source.Name,
    };

    /// <summary>Gets the name that a screen reader announces.</summary>
    internal string Accessible => Item is null
        ? $"{Title}, {Source.Adapter}, {Remark}"
        : $"{Title}, {(IsSelected ? $"selected {Note}" : "not selected")}, from {Source.Name}";

    /// <summary>Gets the text after the title.</summary>
    internal string Note => (Item, IsSelected) switch
    {
        (null, _) => Remark,
        (_, false) => string.Empty,
        _ => Remark.Length == 0 ? $"as {Name}" : $"as {Name}, {Remark}",
    };

    /// <summary>Gets the schema or attached database of a table when it is not the usual one of its source.</summary>
    private string? Place => Source switch
    {
        FileSession => Item?.Database,
        NativeSession when Item?.Schema is null or Data.Schema.NativeNames.DefaultSchema => Item?.Database,
        NativeSession when Item?.Database is { } database => $"{database}.{Item?.Schema}",
        _ => Item?.Schema,
    };

    /// <summary>Reports whether the entry contains a text.</summary>
    /// <param name="text">Text.</param>
    /// <returns>Whether it matches.</returns>
    internal bool Matches(string text) => Title.Contains(text, StringComparison.OrdinalIgnoreCase) || Name.Contains(text, StringComparison.OrdinalIgnoreCase);
}
