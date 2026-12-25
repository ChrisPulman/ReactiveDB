// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Reads any part of a relation on demand. A reader sees one consistent version when its source supports that.</summary>
internal interface IRelationReader : IAsyncDisposable
{
    /// <summary>Reads consecutive rows.</summary>
    /// <param name="query">Rows to read.</param>
    /// <param name="offset">First row.</param>
    /// <param name="count">Largest number of rows.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Values in the column order of the table model.</returns>
    ValueTask<object?[][]> ReadAsync(TableQuery query, long offset, int count, CancellationToken cancellationToken);

    /// <summary>Counts matching rows.</summary>
    /// <param name="query">Rows to count.</param>
    /// <param name="cancellationToken">Stops the count.</param>
    /// <returns>The exact count.</returns>
    ValueTask<long> CountAsync(TableQuery query, CancellationToken cancellationToken);
}
