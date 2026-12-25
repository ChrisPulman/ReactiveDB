// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>The part of a source that a catalog read covers.</summary>
/// <param name="Database">Attached database, or null for the primary one.</param>
/// <param name="Schema">Schema, or null for every schema.</param>
/// <param name="Name">Table, view, sequence or routine, or null for all.</param>
/// <param name="Column">Column of the table, or null.</param>
internal sealed record CatalogScope(string? Database, string? Schema = null, string? Name = null, string? Column = null)
{
    /// <summary>Marker of the schema of one of several tables, followed by its position.</summary>
    private const string SchemaMarker = "@s";

    /// <summary>Marker of the name of one of several tables, followed by its position.</summary>
    private const string TableMarker = "@t";

    /// <summary>Gets the scope of everything in the primary database.</summary>
    internal static CatalogScope Primary { get; } = new((string?)null);

    /// <summary>Gets several tables to read at once, or none when the other members describe the scope.</summary>
    internal IReadOnlyList<CatalogItem> Tables { get; init; } = [];

    /// <summary>Creates the scope of an entry.</summary>
    /// <param name="item">Entry, or null for the primary database.</param>
    /// <returns>The scope.</returns>
    internal static CatalogScope Of(CatalogItem? item) => item switch
    {
        null or { Kind: CatalogKind.Source } => Primary,
        { Kind: CatalogKind.Database } => new(item.Database ?? item.Name),
        { Kind: CatalogKind.Schema } => new(item.Database, item.Name),
        { Kind: CatalogKind.Folder } => new(item.Database, item.Schema, item.Owner),
        { Kind: CatalogKind.Column } => new(item.Database, item.Schema, item.Owner, item.Name),
        { Owner: { } owner } => new(item.Database, item.Schema, owner),
        _ => new(item.Database, item.Schema, item.Name),
    };

    /// <summary>Writes the condition that finds <see cref="Tables"/>. Its markers need the values of <see cref="AddTables"/>.</summary>
    /// <param name="schema">Expression of the schema name, or null when the source has no schemas.</param>
    /// <param name="table">Expression of the table name.</param>
    /// <returns>The condition in parentheses.</returns>
    internal string Choice(string? schema, string table)
    {
        var text = new StringBuilder();
        for (var index = 0; index < Tables.Count; index++)
        {
            _ = text.Append(index == 0 ? "(" : " OR ");
            if (schema is not null)
            {
                _ = text.Append(CultureInfo.InvariantCulture, $"{schema} = {SchemaMarker}{index} AND ");
            }

            _ = text.Append(CultureInfo.InvariantCulture, $"{table} = {TableMarker}{index}");
        }

        return text.Append(')').ToString();
    }

    /// <summary>Supplies the values for <see cref="Choice"/>.</summary>
    /// <param name="values">Values by marker.</param>
    internal void AddTables(Dictionary<string, object?> values)
    {
        for (var index = 0; index < Tables.Count; index++)
        {
            var table = Tables[index];
            values.Add(string.Create(CultureInfo.InvariantCulture, $"{TableMarker}{index}"), table.Name);
            if (table.Schema is not null)
            {
                values.Add(string.Create(CultureInfo.InvariantCulture, $"{SchemaMarker}{index}"), table.Schema);
            }
        }
    }
}
