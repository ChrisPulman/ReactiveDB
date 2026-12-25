// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Reads the catalog of one kind of source. <see cref="SchemaCatalog"/> turns what it finds into the explorer tree and definitions.</summary>
internal interface ICatalogSource
{
    /// <summary>Gets a value indicating whether tables live in named schemas.</summary>
    bool HasSchemas { get; }

    /// <summary>Gets a value indicating whether tables arrive in an order that matters, such as that of worksheets.</summary>
    bool KeepsOrder => false;

    /// <summary>Lists schemas and databases.</summary>
    /// <param name="parent">Database entry, or null for the source.</param>
    /// <param name="cancellationToken">Stops discovery.</param>
    /// <returns>Schemas, then databases, in display order.</returns>
    IAsyncEnumerable<CatalogItem> ScopesAsync(CatalogItem? parent, CancellationToken cancellationToken);

    /// <summary>Lists tables and views in any order without counting rows.</summary>
    /// <param name="scope">Schema, or database when the source has no schemas.</param>
    /// <param name="cancellationToken">Stops discovery.</param>
    /// <returns>Relation entries.</returns>
    IAsyncEnumerable<CatalogItem> RelationsAsync(CatalogScope scope, CancellationToken cancellationToken);

    /// <summary>Counts the entries that need folders.</summary>
    /// <param name="scope">Schema, or database when the source has no schemas.</param>
    /// <param name="cancellationToken">Stops the count.</param>
    /// <returns>The numbers.</returns>
    ValueTask<CatalogCounts> CountAsync(CatalogScope scope, CancellationToken cancellationToken);

    /// <summary>Lists sequences or routines in any order.</summary>
    /// <param name="scope">Schema, or database when the source has no schemas.</param>
    /// <param name="kind">Sequence or routine.</param>
    /// <param name="cancellationToken">Stops discovery.</param>
    /// <returns>Entries.</returns>
    IAsyncEnumerable<CatalogItem> ProgramsAsync(CatalogScope scope, CatalogKind kind, CancellationToken cancellationToken);

    /// <summary>Reads facts about one table or about every table in a scope with a fixed number of queries.</summary>
    /// <param name="scope">Database, schema or table.</param>
    /// <param name="parts">Facts to read.</param>
    /// <param name="builder">Receives the facts.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Completion of the read.</returns>
    ValueTask ReadAsync(CatalogScope scope, ModelParts parts, ModelBuilder builder, CancellationToken cancellationToken);

    /// <summary>Finds tables, views and columns by name.</summary>
    /// <param name="search">Text to find.</param>
    /// <param name="limit">Most entries to return.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>Relations, then columns, best matches first.</returns>
    ValueTask<List<CatalogItem>> SearchAsync(CatalogSearch search, int limit, CancellationToken cancellationToken);

    /// <summary>Reads with one query which tables of a database refer to which others.</summary>
    /// <param name="database">Attached database, or null for the primary one.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The references, which are empty when the source has none.</returns>
    ValueTask<ReferenceGraph> ReferencesAsync(string? database, CancellationToken cancellationToken);

    /// <summary>Finds other entries that refer to an entry.</summary>
    /// <param name="scope">Table, view, sequence or column.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>Dependent entries outside the table itself, or null when the source cannot tell.</returns>
    ValueTask<List<DependentModel>?> DependentsAsync(CatalogScope scope, CancellationToken cancellationToken);

    /// <summary>Reads a sequence.</summary>
    /// <param name="item">Sequence entry.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The sequence, or null when it does not exist.</returns>
    ValueTask<SequenceDetails?> SequenceAsync(CatalogItem item, CancellationToken cancellationToken);

    /// <summary>Reads a routine.</summary>
    /// <param name="item">Routine entry.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The routine, or null when it does not exist.</returns>
    ValueTask<RoutineDetails?> RoutineAsync(CatalogItem item, CancellationToken cancellationToken);
}
