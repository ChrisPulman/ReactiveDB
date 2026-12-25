// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Divides a stream of rows into parts of a limited size, which are read one after the other.</summary>
/// <param name="rows">Stream.</param>
/// <param name="size">Largest number of rows in a part.</param>
internal sealed class RowParts(IAsyncEnumerator<object?[]> rows, long size)
{
    /// <summary>Gets a value indicating whether another part follows.</summary>
    internal bool HasMore { get; private set; }

    /// <summary>Moves to the first row.</summary>
    /// <returns>Work that completes when it is known whether there are rows.</returns>
    internal async ValueTask StartAsync() => HasMore = await rows.MoveNextAsync().ConfigureAwait(false);

    /// <summary>Reads the next part.</summary>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Rows.</returns>
    internal async IAsyncEnumerable<object?[]> NextAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        for (long count = 0; HasMore && count < size; count++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return rows.Current;
            await StartAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Counts the rows that were not read.</summary>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Number of rows.</returns>
    internal async ValueTask<long> CountRestAsync(CancellationToken cancellationToken)
    {
        long count = 0;
        while (HasMore)
        {
            cancellationToken.ThrowIfCancellationRequested();
            count++;
            await StartAsync().ConfigureAwait(false);
        }

        return count;
    }
}
