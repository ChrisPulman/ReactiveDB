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

    /// <summary>Executes a parsed query on a stable row view.</summary>
    /// <param name="statement">Validated SQL syntax.</param>
    /// <param name="cancellationToken">Enumeration cancellation.</param>
    /// <returns>Projected rows.</returns>
    SqlResult Query(Match statement, CancellationToken cancellationToken);
}
