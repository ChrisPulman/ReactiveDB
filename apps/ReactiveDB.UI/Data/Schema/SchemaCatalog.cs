// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Turns the catalog of any source into the explorer tree, definitions, search results and dependencies.</summary>
/// <param name="source">Reads the catalog.</param>
internal sealed class SchemaCatalog(ICatalogSource source) : ISchemaCatalog
{
    /// <summary>Most referring tables that are named in a query. Sources limit the number of values, so that more are found among all tables.</summary>
    private const int MostNames = 400;

    /// <inheritdoc/>
    public IAsyncEnumerable<CatalogItem> BrowseAsync(CatalogItem? parent, CancellationToken cancellationToken) => parent switch
    {
        null or { Kind: CatalogKind.Source or CatalogKind.Database or CatalogKind.Schema } => ScopeAsync(parent, cancellationToken),
        { Kind: CatalogKind.Folder } => FolderAsync(parent, cancellationToken),
        { IsRelation: true } => RelationAsync(parent, cancellationToken),
        _ => AsyncEnumerable.Empty<CatalogItem>(),
    };

    /// <inheritdoc/>
    public async ValueTask<TableModel> DescribeAsync(CatalogItem relation, CancellationToken cancellationToken)
    {
        var table = await ReadAsync(relation, ModelParts.All, cancellationToken).ConfigureAwait(false) ?? throw Missing(relation);
        if (table.Item.Kind is not CatalogKind.Table)
        {
            return table;
        }

        var references = await source.ReferencesAsync(table.Item.Database, cancellationToken).ConfigureAwait(false);
        var referring = references.Referring(table.Item);
        return referring.Count == 0 ? table : table with { ReferencedBy = await ReadAsync(referring, relation, cancellationToken).ConfigureAwait(false) };
    }

    /// <inheritdoc/>
    public async ValueTask<IReadOnlyList<CatalogItem>> SearchAsync(string text, int limit, CancellationToken cancellationToken)
    {
        var search = CatalogSearch.Parse(text);
        if (search.Text.Length + search.Owner.Length == 0 || limit <= 0)
        {
            return [];
        }

        var found = await source.SearchAsync(search, limit, cancellationToken).ConfigureAwait(false);

        // A dot can also be part of a name, such as a file name.
        return found.Count == 0 && search.Owner.Length != 0
            ? await source.SearchAsync(new(string.Empty, CatalogSearch.Normalize(text)), limit, cancellationToken).ConfigureAwait(false)
            : found;
    }

    /// <inheritdoc/>
    public async ValueTask<IReadOnlyList<TableModel>> DatabaseModelAsync(CatalogItem? scope, IProgress<long>? progress, CancellationToken cancellationToken)
    {
        var builder = new ModelBuilder(progress);
        await source.ReadAsync(CatalogScope.Of(scope), ModelParts.All, builder, cancellationToken).ConfigureAwait(false);
        return builder.Build();
    }

    /// <inheritdoc/>
    public async ValueTask<IReadOnlyList<DependentModel>?> DependentsAsync(CatalogItem item, CancellationToken cancellationToken)
    {
        var scope = CatalogScope.Of(item);
        var dependents = await source.DependentsAsync(scope, cancellationToken).ConfigureAwait(false);
        dependents?.Sort(CatalogOrder.Compare);
        if (dependents is null || scope.Column is not { } column)
        {
            return dependents;
        }

        var relation = new CatalogItem(CatalogKind.Table, scope.Name ?? string.Empty, scope.Schema, null, scope.Database);
        var table = await ReadAsync(relation, ModelParts.Contents, cancellationToken).ConfigureAwait(false);
        return table is null ? dependents : [.. ColumnUses.Find(table, column), .. dependents];
    }

    /// <inheritdoc/>
    public async ValueTask<SequenceDetails> SequenceAsync(CatalogItem sequence, CancellationToken cancellationToken) =>
        await source.SequenceAsync(sequence, cancellationToken).ConfigureAwait(false) ?? throw Missing(sequence);

    /// <inheritdoc/>
    public async ValueTask<RoutineDetails> RoutineAsync(CatalogItem routine, CancellationToken cancellationToken) =>
        await source.RoutineAsync(routine, cancellationToken).ConfigureAwait(false) ?? throw Missing(routine);

    /// <summary>Marks an entry of a database that cannot be changed.</summary>
    /// <param name="item">Entry.</param>
    /// <param name="parent">Entry above it, or null.</param>
    /// <returns>The entry with the mark of its parent.</returns>
    private static CatalogItem Inherit(CatalogItem item, CatalogItem? parent) => parent is { IsReadOnly: true } && !item.IsReadOnly ? item with { IsReadOnly = true } : item;

    /// <summary>Marks a definition that belongs to a database that cannot be changed.</summary>
    /// <param name="table">Definition.</param>
    /// <param name="relation">Requested entry.</param>
    /// <returns>The definition with the mark of its entry.</returns>
    private static TableModel Mark(TableModel table, CatalogItem relation)
    {
        if (!relation.IsReadOnly || table.Item.IsReadOnly)
        {
            return table;
        }

        var item = table.Item with { IsReadOnly = true };
        return table with { Item = item, ReadOnlyReason = table.ReadOnlyReason ?? CatalogEntries.ReadOnlyReason(item) };
    }

    /// <summary>Explains that an entry disappeared.</summary>
    /// <param name="item">Requested entry.</param>
    /// <returns>The error.</returns>
    private static InvalidOperationException Missing(CatalogItem item) => new($"'{item.Name}' no longer exists. Refresh the explorer.");

    /// <summary>Selects the facts shown in a folder.</summary>
    /// <param name="contents">Kind of its entries.</param>
    /// <returns>The facts to read.</returns>
    private static ModelParts Parts(CatalogKind contents) => contents switch
    {
        CatalogKind.Key => ModelParts.Keys | ModelParts.Checks,
        CatalogKind.ForeignKey => ModelParts.ForeignKeys,
        CatalogKind.Index => ModelParts.Indexes,
        CatalogKind.Trigger => ModelParts.Triggers,
        _ => ModelParts.None,
    };

    /// <summary>Lists the tables, views, folders, schemas and databases directly below an entry.</summary>
    /// <param name="parent">Schema or database, or null for the source.</param>
    /// <param name="cancellationToken">Stops discovery.</param>
    /// <returns>Explorer entries.</returns>
    private async IAsyncEnumerable<CatalogItem> ScopeAsync(CatalogItem? parent, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (!source.HasSchemas || parent is { Kind: CatalogKind.Schema })
        {
            await foreach (var item in ContentsAsync(parent, cancellationToken).ConfigureAwait(false))
            {
                yield return Inherit(item, parent);
            }
        }

        if (parent is { Kind: CatalogKind.Schema })
        {
            yield break;
        }

        await foreach (var item in source.ScopesAsync(parent, cancellationToken).ConfigureAwait(false))
        {
            yield return Inherit(item, parent);
        }
    }

    /// <summary>Lists tables, then views, then folders.</summary>
    /// <param name="parent">Schema or database, or null for the source.</param>
    /// <param name="cancellationToken">Stops discovery.</param>
    /// <returns>Explorer entries.</returns>
    private async IAsyncEnumerable<CatalogItem> ContentsAsync(CatalogItem? parent, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var scope = CatalogScope.Of(parent);
        var relations = await source.RelationsAsync(scope, cancellationToken).ToListAsync(cancellationToken).ConfigureAwait(false);
        if (!source.KeepsOrder)
        {
            relations.Sort(CatalogOrder.Compare);
        }

        foreach (var kind in (CatalogKind[])[CatalogKind.Table, CatalogKind.View])
        {
            foreach (var relation in relations)
            {
                if (relation.Kind == kind)
                {
                    yield return relation;
                }
            }
        }

        var counts = await source.CountAsync(scope, cancellationToken).ConfigureAwait(false);
        if (counts.Sequences != 0)
        {
            yield return CatalogEntries.Folder(parent, "Sequences", CatalogKind.Sequence, counts.Sequences);
        }

        if (counts.Routines != 0)
        {
            yield return CatalogEntries.Folder(parent, "Functions", CatalogKind.Routine, counts.Routines);
        }
    }

    /// <summary>Lists the entries of a folder.</summary>
    /// <param name="folder">Folder below a table or schema.</param>
    /// <param name="cancellationToken">Stops discovery.</param>
    /// <returns>Explorer entries.</returns>
    private async IAsyncEnumerable<CatalogItem> FolderAsync(CatalogItem folder, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (folder.Contents is CatalogKind.Sequence or CatalogKind.Routine)
        {
            var programs = source.ProgramsAsync(CatalogScope.Of(folder), folder.Contents, cancellationToken);
            foreach (var program in await CatalogOrder.SortAsync(programs, cancellationToken).ConfigureAwait(false))
            {
                yield return Inherit(program, folder);
            }

            yield break;
        }

        var relation = new CatalogItem(CatalogKind.Table, folder.Owner ?? string.Empty, folder.Schema, null, folder.Database) { IsReadOnly = folder.IsReadOnly };
        var table = await ReadAsync(relation, Parts(folder.Contents), cancellationToken).ConfigureAwait(false) ?? throw Missing(relation);
        foreach (var item in CatalogEntries.Inside(table, folder.Contents))
        {
            yield return item;
        }
    }

    /// <summary>Lists the columns and folders of a table or view.</summary>
    /// <param name="relation">Table or view.</param>
    /// <param name="cancellationToken">Stops discovery.</param>
    /// <returns>Explorer entries.</returns>
    /// <exception cref="InvalidOperationException">The relation is gone or refers to something that is gone.</exception>
    private async IAsyncEnumerable<CatalogItem> RelationAsync(CatalogItem relation, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var table = await ReadAsync(relation, ModelParts.Contents, cancellationToken).ConfigureAwait(false) ?? throw Missing(relation);
        if (table.Columns.Count == 0 && await ProblemAsync(relation, cancellationToken).ConfigureAwait(false) is { } problem)
        {
            throw new InvalidOperationException(problem);
        }

        foreach (var item in CatalogEntries.Below(table))
        {
            yield return item;
        }
    }

    /// <summary>Finds out why a relation shows no columns.</summary>
    /// <param name="relation">Table or view.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>What the source says about a broken view, or null when nothing is wrong.</returns>
    private async ValueTask<string?> ProblemAsync(CatalogItem relation, CancellationToken cancellationToken)
    {
        var table = await ReadAsync(relation, ModelParts.Tables, cancellationToken).ConfigureAwait(false);
        return table?.ReadOnlyReason is { } reason && reason != CatalogEntries.ReadOnlyReason(table.Item) ? reason : null;
    }

    /// <summary>Reads facts about one table or view.</summary>
    /// <param name="relation">Table or view.</param>
    /// <param name="parts">Facts to read.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The facts, or null when the relation does not exist.</returns>
    private async ValueTask<TableModel?> ReadAsync(CatalogItem relation, ModelParts parts, CancellationToken cancellationToken)
    {
        var builder = new ModelBuilder(null);
        if ((parts & ModelParts.Tables) == 0)
        {
            _ = builder.Add(relation);
        }

        await source.ReadAsync(CatalogScope.Of(relation), parts, builder, cancellationToken).ConfigureAwait(false);
        TableModel? found = null;
        foreach (var table in builder.Build())
        {
            // Servers that ignore case can return several tables, of which only one has the exact name.
            found = table.Item.Name == relation.Name || found is null ? table : found;
        }

        return found is null ? null : Mark(found, relation);
    }

    /// <summary>Reads several tables with a fixed number of queries.</summary>
    /// <param name="tables">Tables of one database.</param>
    /// <param name="relation">Table that they refer to.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Their definitions in the same order, without those that no longer exist.</returns>
    private async ValueTask<IReadOnlyList<TableModel>> ReadAsync(IReadOnlyList<CatalogItem> tables, CatalogItem relation, CancellationToken cancellationToken)
    {
        var schema = tables[0].Schema;
        foreach (var table in tables)
        {
            schema = table.Schema == schema ? schema : null;
        }

        var builder = new ModelBuilder(null);
        var scope = new CatalogScope(tables[0].Database, schema) { Tables = tables.Count > MostNames ? [] : tables };
        await source.ReadAsync(scope, ModelParts.All, builder, cancellationToken).ConfigureAwait(false);
        var found = new Dictionary<(string? Schema, string Name), TableModel>();
        foreach (var table in builder.Build())
        {
            found.Add((table.Item.Schema, table.Item.Name), table);
        }

        var models = new List<TableModel>(tables.Count);
        foreach (var table in tables)
        {
            if (found.TryGetValue((table.Schema, table.Name), out var model))
            {
                models.Add(Mark(model, relation));
            }
        }

        return models;
    }
}
