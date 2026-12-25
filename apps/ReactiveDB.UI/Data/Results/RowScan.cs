// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveUI.Primitives;

namespace ReactiveDB.UI.Data.Results;

/// <summary>Reads rows in order from any source.</summary>
internal static class RowScan
{
    /// <summary>Longest wait for a row that a source announced.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);

    /// <summary>Reads consecutive rows, waiting until each of them is loaded.</summary>
    /// <param name="source">Rows.</param>
    /// <param name="from">First row.</param>
    /// <param name="to">Row after the last one.</param>
    /// <param name="cancellationToken">Stops reading.</param>
    /// <returns>The rows.</returns>
    /// <exception cref="TimeoutException">The source did not deliver a row.</exception>
    internal static async IAsyncEnumerable<object?[]> ReadAsync(IRowSource source, int from, int to, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var arrived = new SemaphoreSlim(0);
        using var subscription = source.Changed?.Subscribe(_ => arrived.Release());
        for (var index = from; index < Math.Min(to, source.Count); index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = source.Row(index);
            while (row is null)
            {
                if (!await arrived.WaitAsync(Patience, cancellationToken).ConfigureAwait(false))
                {
                    throw new TimeoutException($"Row {index + 1:N0} did not arrive. Try again when the source responds.");
                }

                row = source.Row(index);
            }

            yield return row;
        }
    }
}
