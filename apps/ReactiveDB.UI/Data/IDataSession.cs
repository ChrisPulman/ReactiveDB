// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data;

/// <summary>An open data source. Members can block on input and output, so callers use a worker thread.</summary>
internal interface IDataSession : IAsyncDisposable
{
    /// <summary>Gets the short display name.</summary>
    string Name { get; }

    /// <summary>Gets the adapter name.</summary>
    string Adapter { get; }

    /// <summary>Gets a location without credentials.</summary>
    string Location { get; }

    /// <summary>Gets a value indicating whether result rows can be stored as a new table.</summary>
    bool CanImport { get; }

    /// <summary>Gets a value indicating whether the user asked to refuse every change.</summary>
    bool IsReadOnly => false;

    /// <summary>Gets a signal raised after another writer commits, or null when the source cannot report changes.</summary>
    IObservable<long>? Changes { get; }

    /// <summary>Gets SQL that suits a new, empty editor.</summary>
    string StarterSql { get; }

    /// <summary>Gets the SQL writer for this source.</summary>
    ISqlDialect Dialect => throw new NotSupportedException();

    /// <summary>Gets the row editor, or null when rows cannot be changed.</summary>
    IRowEditor? Editor => null;

    /// <summary>Gets the reader of definitions, search results and dependencies, or null when the source has no catalog.</summary>
    ISchemaCatalog? Catalog => null;

    /// <summary>Opens the private execution scope of an editor. Each editor owns one.</summary>
    /// <returns>The scope, which connects when it is first used.</returns>
    IQueryChannel OpenChannel() => new SessionChannel(this);

    /// <summary>Reads the complete definition of a relation.</summary>
    /// <param name="relation">Table or view.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The definition.</returns>
    /// <exception cref="NotSupportedException">The source does not offer this operation.</exception>
    ValueTask<TableModel> DescribeAsync(CatalogItem relation, CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <summary>Opens a reader that returns any part of a relation without loading the rest.</summary>
    /// <returns>The reader.</returns>
    /// <exception cref="NotSupportedException">The source does not offer this operation.</exception>
    IRelationReader OpenReader() => throw new NotSupportedException();

    /// <summary>Stores typed rows in a new or existing table. A failure leaves the destination unchanged.</summary>
    /// <param name="request">Destination and treatment of existing rows.</param>
    /// <param name="rows">Typed rows in the column order of the request.</param>
    /// <param name="progress">Receives the number of rows staged so far.</param>
    /// <param name="cancellationToken">Undoes the work.</param>
    /// <returns>The number of stored rows.</returns>
    /// <exception cref="NotSupportedException">The source does not offer this operation.</exception>
    ValueTask<long> StoreAsync(StoreRequest request, RowShape rows, IProgress<long> progress, CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <summary>Lists entries below a catalog item.</summary>
    /// <param name="parent">Parent entry, or null for the source itself.</param>
    /// <param name="cancellationToken">Stops discovery.</param>
    /// <returns>Child entries.</returns>
    IAsyncEnumerable<CatalogItem> BrowseAsync(CatalogItem? parent, CancellationToken cancellationToken);

    /// <summary>Runs a script. Returned rows are read lazily using the same token.</summary>
    /// <param name="sql">Script in the dialect of the source.</param>
    /// <param name="cancellationToken">Stops execution and row reads.</param>
    /// <returns>The final result.</returns>
    ValueTask<ExecutionResult> ExecuteAsync(string sql, CancellationToken cancellationToken);

    /// <summary>Creates a query that reads a relation.</summary>
    /// <param name="relation">Table or view.</param>
    /// <returns>SQL in the dialect of the source.</returns>
    string SelectSql(CatalogItem relation);

    /// <summary>Creates a table and stores every row. A failed import leaves no table.</summary>
    /// <param name="table">Requested table name.</param>
    /// <param name="rows">Typed rows.</param>
    /// <param name="progress">Receives the number of rows staged so far.</param>
    /// <param name="cancellationToken">Rolls the import back.</param>
    /// <returns>The number of stored rows.</returns>
    ValueTask<long> ImportAsync(string table, RowShape rows, IProgress<long> progress, CancellationToken cancellationToken);
}
