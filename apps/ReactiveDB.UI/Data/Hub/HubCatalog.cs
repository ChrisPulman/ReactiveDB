// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Hub;

/// <summary>Lists the tables of other sources beside the tables in memory.</summary>
/// <param name="hub">Combined sources.</param>
/// <param name="inner">Catalog of the engine.</param>
internal sealed class HubCatalog(HubSession hub, ICatalogSource inner) : ICatalogSource
{
    /// <inheritdoc/>
    public bool HasSchemas => true;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerable<CatalogItem> ScopesAsync(CatalogItem? parent, CancellationToken cancellationToken) => inner.ScopesAsync(parent, cancellationToken);

    /// <inheritdoc/>
    public async IAsyncEnumerable<CatalogItem> RelationsAsync(CatalogScope scope, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var relation in inner.RelationsAsync(scope, cancellationToken).ConfigureAwait(false))
        {
            yield return relation;
        }

        foreach (var table in Tables(scope))
        {
            yield return table.Item;
        }
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<CatalogCounts> CountAsync(CatalogScope scope, CancellationToken cancellationToken) => inner.CountAsync(scope, cancellationToken);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerable<CatalogItem> ProgramsAsync(CatalogScope scope, CatalogKind kind, CancellationToken cancellationToken) => inner.ProgramsAsync(scope, kind, cancellationToken);

    /// <inheritdoc/>
    public async ValueTask ReadAsync(CatalogScope scope, ModelParts parts, ModelBuilder builder, CancellationToken cancellationToken)
    {
        await inner.ReadAsync(scope, parts, builder, cancellationToken).ConfigureAwait(false);
        foreach (var table in Tables(scope))
        {
            var item = table.Item;
            var draft = builder.Find(item.Schema, item.Name) ?? builder.Find(null, item.Name) ?? builder.Add(item);
            draft.ReadOnlyReason = $"This table belongs to {table.Source.Name}. Change its rows there, or load it into memory.";
            draft.Rows = table.Origin.Rows;
            draft.Comment = $"{table.OriginName} in {table.Source.Name}";
            if ((parts & ModelParts.Columns) != 0)
            {
                foreach (var column in table.Columns)
                {
                    draft.Columns.Add(table.Model(column));
                }
            }

            if ((parts & ModelParts.Keys) != 0)
            {
                AddKey(draft, table);
            }

            builder.Count();
        }
    }

    /// <inheritdoc/>
    public async ValueTask<List<CatalogItem>> SearchAsync(CatalogSearch search, int limit, CancellationToken cancellationToken)
    {
        var relations = new List<CatalogItem>();
        var columns = new List<CatalogItem>();
        foreach (var item in await inner.SearchAsync(search, limit, cancellationToken).ConfigureAwait(false))
        {
            (item.IsRelation ? relations : columns).Add(item);
        }

        foreach (var table in Tables(CatalogScope.Primary))
        {
            if (search.Matches(NativeNames.DefaultSchema, table.Name))
            {
                relations.Add(table.Item);
            }

            foreach (var column in table.Columns)
            {
                if (search.Matches(table.Name, column.Name))
                {
                    columns.Add(new(CatalogKind.Column, column.Name, NativeNames.DefaultSchema, table.Model(column).Type) { Owner = table.Name, IsReadOnly = true });
                }
            }
        }

        return search.Select(relations, columns, limit);
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<ReferenceGraph> ReferencesAsync(string? database, CancellationToken cancellationToken) => inner.ReferencesAsync(database, cancellationToken);

    /// <inheritdoc/>
    public ValueTask<List<DependentModel>?> DependentsAsync(CatalogScope scope, CancellationToken cancellationToken) =>
        scope.Name is { } name && hub.Find(name) is not null ? ValueTask.FromResult<List<DependentModel>?>([]) : inner.DependentsAsync(scope, cancellationToken);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<SequenceDetails?> SequenceAsync(CatalogItem item, CancellationToken cancellationToken) => inner.SequenceAsync(item, cancellationToken);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<RoutineDetails?> RoutineAsync(CatalogItem item, CancellationToken cancellationToken) => inner.RoutineAsync(item, cancellationToken);

    /// <summary>Adds the columns that identify a row.</summary>
    /// <param name="draft">Receives the key.</param>
    /// <param name="table">Combined table.</param>
    private static void AddKey(TableDraft draft, HubTable table)
    {
        var names = new List<string>();
        foreach (var key in table.Origin.RowKey)
        {
            foreach (var column in table.Columns)
            {
                if (column.Origin.Name == key)
                {
                    names.Add(column.Name);
                }
            }
        }

        if (names.Count != 0)
        {
            draft.AddKey(new(null, true, names));
        }
    }

    /// <summary>Selects the tables of other sources in a scope.</summary>
    /// <param name="scope">Scope.</param>
    /// <returns>Tables that are not in memory.</returns>
    private List<HubTable> Tables(CatalogScope scope)
    {
        var tables = new List<HubTable>();
        if (scope.Database is not null || scope.Schema is not (null or NativeNames.DefaultSchema))
        {
            return tables;
        }

        foreach (var table in hub.Tables)
        {
            if ((scope.Name is null || table.Name.Equals(scope.Name, StringComparison.OrdinalIgnoreCase)) && !hub.IsLoaded(table))
            {
                tables.Add(table);
            }
        }

        return tables;
    }
}
