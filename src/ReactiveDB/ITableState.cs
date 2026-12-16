// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Provides copy-on-write isolation for heterogeneous catalog entries.</summary>
internal interface ITableState
{
    /// <summary>Creates a private view over the current immutable index.</summary>
    /// <param name="trackChanges">Track affected primary keys for journal writes.</param>
    /// <returns>An independently writable table.</returns>
    ITableState Fork(bool trackChanges);

    /// <summary>Applies a statement to this transaction-local table.</summary>
    /// <param name="command">Parsed SQL write.</param>
    /// <param name="transaction">Source catalog for inserts.</param>
    /// <param name="output">Optional projected rows.</param>
    /// <param name="token">Cancellation before publication.</param>
    /// <returns>Number of affected rows.</returns>
    ValueTask<long> ExecuteAsync(Match command, DatabaseTransaction transaction, List<IReadOnlyDictionary<string, object?>>? output, CancellationToken token);

    /// <summary>Executes a parsed query on a stable row view.</summary>
    /// <param name="statement">Validated SQL syntax.</param>
    /// <param name="catalog">Snapshot resolver and current view nesting depth.</param>
    /// <param name="cancellationToken">Enumeration cancellation.</param>
    /// <returns>Projected rows.</returns>
    SqlResult Query(Match statement, SqlCatalog catalog, CancellationToken cancellationToken);
}
