// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Streams captured catalog rows with independent cancellation for each reader.</summary>
/// <param name="fields">Column names in projection order.</param>
/// <param name="rows">Snapshot-bound listing.</param>
/// <param name="token">Statement cancellation.</param>
internal sealed class SqlCatalogRows(string[] fields, IEnumerable<object?[]> rows, CancellationToken token) : IAsyncEnumerable<SqlOutputRow>
{
    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerator<SqlOutputRow> GetAsyncEnumerator(CancellationToken cancellationToken) =>
        Read(cancellationToken).ToAsyncEnumerable().GetAsyncEnumerator(cancellationToken);

    /// <summary>Shares immutable column positions across rows in this traversal.</summary>
    /// <param name="cancellation">Reader cancellation.</param>
    /// <returns>One row per visible catalog entry.</returns>
    private IEnumerable<SqlOutputRow> Read(CancellationToken cancellation)
    {
        token.ThrowIfCancellationRequested();
        cancellation.ThrowIfCancellationRequested();
        var positions = new Dictionary<string, int>(fields.Length, StringComparer.OrdinalIgnoreCase);
        foreach (var field in fields)
        {
            positions.Add(field, positions.Count);
        }

        foreach (var row in rows)
        {
            token.ThrowIfCancellationRequested();
            cancellation.ThrowIfCancellationRequested();
            yield return new(positions, row);
        }
    }
}
