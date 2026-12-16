// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Marks a changing recursive input whose contents are stable for one generation only.</summary>
/// <param name="rows">Rows retained by the recursive operator.</param>
internal sealed class SqlRecursiveRows(List<Row> rows) : IAsyncEnumerable<Row>
{
    /// <summary>Current row stream.</summary>
    private readonly IAsyncEnumerable<Row> _source = rows.ToAsyncEnumerable();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerator<Row> GetAsyncEnumerator(CancellationToken cancellationToken = default) => _source.GetAsyncEnumerator(cancellationToken);
}
