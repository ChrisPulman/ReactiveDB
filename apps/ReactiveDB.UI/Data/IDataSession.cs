// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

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

    /// <summary>Gets a signal raised after another writer commits, or null when the source cannot report changes.</summary>
    IObservable<long>? Changes { get; }

    /// <summary>Gets SQL that suits a new, empty editor.</summary>
    string StarterSql { get; }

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

    /// <summary>Creates a query that reads a bounded page from a relation.</summary>
    /// <param name="relation">Table or view.</param>
    /// <param name="limit">Maximum rows.</param>
    /// <returns>SQL in the dialect of the source.</returns>
    string SelectSql(CatalogItem relation, int limit);

    /// <summary>Creates a table and stores every row in one transaction.</summary>
    /// <param name="table">Requested table name.</param>
    /// <param name="rows">Typed rows.</param>
    /// <param name="progress">Receives the number of rows staged so far.</param>
    /// <param name="cancellationToken">Rolls the import back.</param>
    /// <returns>The number of stored rows.</returns>
    ValueTask<long> ImportAsync(string table, RowShape rows, IProgress<long> progress, CancellationToken cancellationToken);
}
