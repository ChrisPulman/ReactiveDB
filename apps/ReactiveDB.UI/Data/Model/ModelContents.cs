// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Model;

/// <summary>The definitions of a source, schema or single relation.</summary>
/// <param name="Tables">Tables and views, ordered by schema and name.</param>
/// <param name="Sequences">Number generators.</param>
/// <param name="Routines">Functions, procedures and macros.</param>
internal sealed record ModelContents(IReadOnlyList<TableModel> Tables, IReadOnlyList<SequenceDetails> Sequences, IReadOnlyList<RoutineDetails> Routines)
{
    /// <summary>Gets the tables outside the scope that have a relation with a table of the scope.</summary>
    internal IReadOnlyList<TableModel> Others { get; private init; } = [];

    /// <summary>Reads definitions.</summary>
    /// <param name="catalog">Catalog of the source.</param>
    /// <param name="scope">Relation, schema or attached database, or null for the whole primary database.</param>
    /// <param name="progress">Receives the number of definitions, or null.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The definitions.</returns>
    internal static async Task<ModelContents> ReadAsync(ISchemaCatalog catalog, CatalogItem? scope, IProgress<long>? progress, CancellationToken cancellationToken)
    {
        if (scope is { IsRelation: true })
        {
            var table = await catalog.DescribeAsync(scope, cancellationToken).ConfigureAwait(false);
            return new([table], await SequencesOfAsync(catalog, table, cancellationToken).ConfigureAwait(false), []);
        }

        var tables = await catalog.DatabaseModelAsync(scope, progress, cancellationToken).ConfigureAwait(false);
        var sequences = new List<SequenceDetails>();
        var routines = new List<RoutineDetails>();
        foreach (var item in await ListAsync(catalog, scope, cancellationToken).ConfigureAwait(false))
        {
            if (item.Kind is CatalogKind.Sequence)
            {
                sequences.Add(await catalog.SequenceAsync(item, cancellationToken).ConfigureAwait(false));
            }
            else
            {
                routines.Add(await catalog.RoutineAsync(item, cancellationToken).ConfigureAwait(false));
            }
        }

        return new(tables, sequences, routines);
    }

    /// <summary>Adds the tables that have a relation with those of a schema, or with a single table.</summary>
    /// <param name="catalog">Catalog of the source.</param>
    /// <param name="scope">Relation, schema or attached database, or null for the whole primary database, which has nothing around it.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The same definitions with the other tables.</returns>
    internal async Task<ModelContents> AddOthersAsync(ISchemaCatalog catalog, CatalogItem? scope, CancellationToken cancellationToken)
    {
        if (scope is not ({ IsRelation: true } or { Kind: CatalogKind.Schema }))
        {
            return this;
        }

        var known = new HashSet<(string? Schema, string Name)>();
        foreach (var table in Tables)
        {
            _ = known.Add((table.Item.Schema, table.Item.Name));
        }

        var database = scope.Database is { } name ? new CatalogItem(CatalogKind.Database, name, null, null, name) : null;
        var all = new List<TableModel>(Tables);
        foreach (var table in await catalog.DatabaseModelAsync(database, null, cancellationToken).ConfigureAwait(false))
        {
            if (known.Add((table.Item.Schema, table.Item.Name)))
            {
                all.Add(table);
            }
        }

        var graph = ModelGraph.Create(all);
        var related = new SortedSet<int>();
        for (var table = 0; table < Tables.Count; table++)
        {
            related.UnionWith(graph.Neighbors(table));
        }

        var others = new List<TableModel>();
        foreach (var table in related)
        {
            if (table >= Tables.Count)
            {
                others.Add(all[table]);
            }
        }

        return this with { Others = others };
    }

    /// <summary>Writes the numbers of tables and views in words.</summary>
    /// <returns>For example 10 tables and 1 view.</returns>
    internal string Describe()
    {
        var views = 0;
        foreach (var table in Tables)
        {
            views += table.Item.Kind is CatalogKind.View ? 1 : 0;
        }

        var text = StatusText.Count(Tables.Count - views, "table");
        return views == 0 ? text : $"{text} and {StatusText.Count(views, "view")}";
    }

    /// <summary>Reads the sequences that number the rows of a table.</summary>
    /// <param name="catalog">Catalog of the source.</param>
    /// <param name="table">Table.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The sequences.</returns>
    private static async Task<List<SequenceDetails>> SequencesOfAsync(ISchemaCatalog catalog, TableModel table, CancellationToken cancellationToken)
    {
        var sequences = new List<SequenceDetails>();
        var names = new HashSet<string>();
        foreach (var column in table.Columns)
        {
            if (PortableDefault.SequenceOf(column.Default) is { } name)
            {
                _ = names.Add(name);
            }
        }

        if (names.Count == 0)
        {
            return sequences;
        }

        foreach (var item in await ListAsync(catalog, null, cancellationToken).ConfigureAwait(false))
        {
            if (item.Kind is CatalogKind.Sequence && names.Contains(item.Name) && (item.Schema is null || item.Schema == table.Item.Schema))
            {
                sequences.Add(await catalog.SequenceAsync(item, cancellationToken).ConfigureAwait(false));
            }
        }

        return sequences;
    }

    /// <summary>Lists the sequences and routines below an entry.</summary>
    /// <param name="catalog">Catalog of the source.</param>
    /// <param name="scope">Schema or database, or null for the primary one.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The entries.</returns>
    private static async Task<List<CatalogItem>> ListAsync(ISchemaCatalog catalog, CatalogItem? scope, CancellationToken cancellationToken)
    {
        var found = new List<CatalogItem>();
        var waiting = new Stack<CatalogItem?>();
        waiting.Push(scope);
        while (waiting.TryPop(out var parent))
        {
            await foreach (var item in catalog.BrowseAsync(parent, cancellationToken).ConfigureAwait(false))
            {
                if (item.Kind is CatalogKind.Sequence or CatalogKind.Routine)
                {
                    found.Add(item);
                }
                else if (item.Kind is CatalogKind.Schema or CatalogKind.Folder)
                {
                    waiting.Push(item);
                }
            }
        }

        return found;
    }
}
