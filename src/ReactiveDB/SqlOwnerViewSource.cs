// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Resolves a pinned owner view's input against its own catalog.</summary>
/// <param name="view">Pinned view definition.</param>
/// <param name="tables">Captured owning catalog.</param>
internal sealed class SqlOwnerViewSource(SqlView view, ImmutableDictionary<string, ITableState> tables) : ISqlSource
{
    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public SqlResult Query(Match statement, SqlCatalog catalog, CancellationToken cancellationToken) =>
        view.QueryOwner(statement, catalog, name => tables.GetValueOrDefault(name) ?? throw SqlSecurityCatalog.Denied(), cancellationToken);
}
