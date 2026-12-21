// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Expands an attached view against its captured database catalog.</summary>
/// <param name="snapshot">Snapshot owning all bound view dependencies.</param>
/// <param name="source">Attached view to execute.</param>
internal sealed class SqlAttachedSource(DatabaseSnapshot snapshot, ISqlSource source) : ISqlSource
{
    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public SqlResult Query(Match statement, SqlCatalog catalog, CancellationToken cancellationToken) =>
        source.Query(statement, catalog with { Resolve = snapshot.ResolveSource }, cancellationToken);

    /// <summary>Describes the attached view against the snapshot that owns its dependencies.</summary>
    /// <returns>Ordered field declarations from the owning catalog.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal IEnumerable<object?[]> Definition() => SqlDescribe.Definition((ITableState)source, snapshot.ResolveSource);
}
