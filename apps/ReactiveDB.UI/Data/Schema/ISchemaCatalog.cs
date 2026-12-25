// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Finds and describes everything stored in a source. Members can block on input and output, so callers use a worker thread.</summary>
internal interface ISchemaCatalog
{
    /// <summary>Lists the entries below a catalog item.</summary>
    /// <param name="parent">Parent entry, or null for the source itself.</param>
    /// <param name="cancellationToken">Stops discovery.</param>
    /// <returns>Entries in display order.</returns>
    IAsyncEnumerable<CatalogItem> BrowseAsync(CatalogItem? parent, CancellationToken cancellationToken);

    /// <summary>Reads the complete definition of a table or view.</summary>
    /// <param name="relation">Table or view.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The definition.</returns>
    /// <exception cref="InvalidOperationException">The relation no longer exists.</exception>
    ValueTask<TableModel> DescribeAsync(CatalogItem relation, CancellationToken cancellationToken);

    /// <summary>Finds tables, views and columns by a part of their name, best matches first. Text such as <c>orders.id</c> also filters the owner.</summary>
    /// <param name="text">Text to find, without regard to case.</param>
    /// <param name="limit">Most entries to return.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>Tables and views, then columns with their <see cref="CatalogItem.Owner"/>.</returns>
    ValueTask<IReadOnlyList<CatalogItem>> SearchAsync(string text, int limit, CancellationToken cancellationToken);

    /// <summary>Reads every table and view of a source, database or schema with a few queries.</summary>
    /// <param name="scope">Schema or attached database, or null for everything in the primary database.</param>
    /// <param name="progress">Receives the number of catalog rows read so far, or null.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Definitions ordered by schema and name.</returns>
    ValueTask<IReadOnlyList<TableModel>> DatabaseModelAsync(CatalogItem? scope, IProgress<long>? progress, CancellationToken cancellationToken);

    /// <summary>Finds what refers to an entry, so that a change can warn first.</summary>
    /// <param name="item">Table, view, sequence or column. A column needs its <see cref="CatalogItem.Owner"/>.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>Dependent entries, or null when the source cannot tell.</returns>
    ValueTask<IReadOnlyList<DependentModel>?> DependentsAsync(CatalogItem item, CancellationToken cancellationToken);

    /// <summary>Reads the settings and current value of a sequence.</summary>
    /// <param name="sequence">Sequence entry.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The sequence.</returns>
    /// <exception cref="InvalidOperationException">The sequence no longer exists.</exception>
    ValueTask<SequenceDetails> SequenceAsync(CatalogItem sequence, CancellationToken cancellationToken);

    /// <summary>Reads the parameters and text of a function or procedure.</summary>
    /// <param name="routine">Routine entry.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The routine.</returns>
    /// <exception cref="InvalidOperationException">The routine no longer exists.</exception>
    ValueTask<RoutineDetails> RoutineAsync(CatalogItem routine, CancellationToken cancellationToken);
}
