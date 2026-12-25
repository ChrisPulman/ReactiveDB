// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Model;

/// <summary>The tables of a source and the references between them.</summary>
internal sealed class ModelGraph
{
    /// <summary>Character that separates the parts of a name and cannot be part of one.</summary>
    private const char Separator = '\0';

    /// <summary>Positions by exact name.</summary>
    private readonly Dictionary<string, int> _exact = [];

    /// <summary>Positions by name without regard to case, because some sources store references as they were typed.</summary>
    private readonly Dictionary<string, int> _similar = NativeWords.Map<int>();

    /// <summary>Related tables by position.</summary>
    private readonly SortedSet<int>[] _neighbors;

    /// <summary>Initializes a new instance of the <see cref="ModelGraph"/> class.</summary>
    /// <param name="tables">Definitions.</param>
    private ModelGraph(IReadOnlyList<TableModel> tables)
    {
        Tables = tables;
        _neighbors = new SortedSet<int>[tables.Count];
        for (var index = 0; index < tables.Count; index++)
        {
            var key = KeyOf(tables[index].Item.Schema, tables[index].Item.Name);
            _ = _exact.TryAdd(key, index);
            _ = _similar.TryAdd(key, index);
            _neighbors[index] = [];
        }

        Links = Connect();
    }

    /// <summary>Gets the definitions, ordered by schema and name.</summary>
    internal IReadOnlyList<TableModel> Tables { get; }

    /// <summary>Gets the references whose tables are both known.</summary>
    internal IReadOnlyList<ModelLink> Links { get; }

    /// <summary>Connects definitions.</summary>
    /// <param name="tables">Definitions, ordered by schema and name.</param>
    /// <returns>The graph.</returns>
    internal static ModelGraph Create(IReadOnlyList<TableModel> tables) => new(tables);

    /// <summary>Finds a table or view.</summary>
    /// <param name="item">Catalog entry.</param>
    /// <returns>Its position, or -1.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal int Find(CatalogItem item) => Find(item.Schema, item.Name);

    /// <summary>Gets the tables that refer to a table or that it refers to.</summary>
    /// <param name="table">Position of the table.</param>
    /// <returns>Positions in ascending order, without the table itself.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal IReadOnlySet<int> Neighbors(int table) => _neighbors[table];

    /// <summary>Gets a table together with its neighbors.</summary>
    /// <param name="table">Position of the table.</param>
    /// <returns>Positions.</returns>
    internal SortedSet<int> Around(int table) => [table, .. _neighbors[table]];

    /// <summary>Selects the tables that a first diagram shows. Tables with the most relations come first when there are too many.</summary>
    /// <param name="limit">Most tables to select.</param>
    /// <param name="schema">Schema of the tables, or null for all.</param>
    /// <returns>Positions.</returns>
    internal SortedSet<int> Choose(int limit, string? schema = null)
    {
        var tables = new List<int>(Tables.Count);
        for (var index = 0; index < Tables.Count; index++)
        {
            if (Tables[index].Item is { Kind: CatalogKind.Table } item && (schema is null || item.Schema == schema))
            {
                tables.Add(index);
            }
        }

        if (tables.Count > limit)
        {
            tables.Sort((left, right) => _neighbors[right].Count.CompareTo(_neighbors[left].Count) is var order && order != 0 ? order : left.CompareTo(right));
            tables.RemoveRange(limit, tables.Count - limit);
        }

        return [.. tables];
    }

    /// <summary>Writes the identity of a table.</summary>
    /// <param name="schema">Schema, or null.</param>
    /// <param name="name">Table name.</param>
    /// <returns>The same text for the same table.</returns>
    private static string KeyOf(string? schema, string name) => $"{schema}{Separator}{name}";

    /// <summary>Finds a table by its name.</summary>
    /// <param name="schema">Schema, or null.</param>
    /// <param name="name">Table name.</param>
    /// <returns>Its position, or -1.</returns>
    private int Find(string? schema, string name)
    {
        var key = KeyOf(schema, name);
        return _exact.TryGetValue(key, out var index) || _similar.TryGetValue(key, out index) ? index : -1;
    }

    /// <summary>Finds both tables of every reference.</summary>
    /// <returns>The references.</returns>
    private List<ModelLink> Connect()
    {
        var links = new List<ModelLink>();
        for (var from = 0; from < Tables.Count; from++)
        {
            var table = Tables[from];
            foreach (var key in table.ForeignKeys)
            {
                var to = Find(key.Target.Schema ?? table.Item.Schema, key.Target.Name);
                if (to < 0)
                {
                    continue;
                }

                links.Add(new(from, to, key));
                if (from == to)
                {
                    continue;
                }

                _ = _neighbors[from].Add(to);
                _ = _neighbors[to].Add(from);
            }
        }

        return links;
    }
}
