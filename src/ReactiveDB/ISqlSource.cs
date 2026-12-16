// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Reads a physical or virtual relation in a pinned catalog.</summary>
internal interface ISqlSource
{
    /// <summary>Executes a parsed query on a stable row view.</summary>
    /// <param name="statement">Validated SQL syntax.</param>
    /// <param name="catalog">Snapshot resolver and current view nesting depth.</param>
    /// <param name="cancellationToken">Enumeration cancellation.</param>
    /// <returns>Projected rows.</returns>
    SqlResult Query(Match statement, SqlCatalog catalog, CancellationToken cancellationToken);
}
