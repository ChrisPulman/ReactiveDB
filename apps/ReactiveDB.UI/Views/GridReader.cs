// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data.Results;

namespace ReactiveDB.UI.Views;

/// <summary>Reads the rows behind a selection.</summary>
internal static class GridReader
{
    /// <summary>Most rows that are requested from a data source for a search or for statistics.</summary>
    internal const int MaximumRequested = 10_000;

    /// <summary>Tells whether every row of a source is searched, and not only those that are loaded.</summary>
    /// <param name="source">Rows.</param>
    /// <returns>Whether the source is small or local.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool ReadsAll(IRowSource source) => source.IsLocal || source.Count <= MaximumRequested;

    /// <summary>Reads consecutive rows. Rows of a large data source are skipped unless they are loaded.</summary>
    /// <param name="source">Rows.</param>
    /// <param name="from">First row.</param>
    /// <param name="to">Row after the last one.</param>
    /// <param name="cancellationToken">Stops reading.</param>
    /// <returns>Rows with their index.</returns>
    internal static async IAsyncEnumerable<(int Index, object?[] Values)> SearchedAsync(IRowSource source, int from, int to, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var end = Math.Min(to, source.Count);
        if (ReadsAll(source))
        {
            var index = from;
            await foreach (var row in source.ScanAsync(from, Math.Max(from, end), cancellationToken).ConfigureAwait(false))
            {
                yield return (index, row);
                index++;
            }

            yield break;
        }

        for (var index = from; index < end; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (source.Loaded(index) is { } row)
            {
                yield return (index, row);
            }
        }
    }
}
