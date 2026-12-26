// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Restores snapshot type resolution during deferred binding without leaking it to the caller.</summary>
/// <param name="rows">Query rows.</param>
/// <param name="definitions">Catalog at the query boundary.</param>
internal sealed class SqlNamedRows(IAsyncEnumerable<Row> rows, SqlDefinitions definitions) : IAsyncEnumerable<Row>
{
    /// <inheritdoc/>
    public IAsyncEnumerator<Row> GetAsyncEnumerator(CancellationToken cancellationToken = default)
    {
        using var scope = SqlNamedType.Enter(definitions);
        return new Cursor(rows.GetAsyncEnumerator(cancellationToken), definitions);
    }

    /// <summary>Applies the same catalog to every enumeration step.</summary>
    /// <param name="inner">Input cursor.</param>
    /// <param name="catalog">Snapshot definitions.</param>
    private sealed class Cursor(IAsyncEnumerator<Row> inner, SqlDefinitions catalog) : IAsyncEnumerator<Row>
    {
        /// <inheritdoc/>
        public Row Current => inner.Current;

        /// <inheritdoc/>
        public async ValueTask<bool> MoveNextAsync()
        {
            using var scope = SqlNamedType.Enter(catalog);
            return await inner.MoveNextAsync().ConfigureAwait(false);
        }

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }
}
