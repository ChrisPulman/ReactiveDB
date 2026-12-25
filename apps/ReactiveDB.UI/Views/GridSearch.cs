// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Results;

namespace ReactiveDB.UI.Views;

/// <summary>Finds text in the loaded rows of a grid.</summary>
/// <param name="source">Rows.</param>
/// <param name="columns">Columns of the result in display order.</param>
/// <param name="text">Text to find, ignoring case.</param>
/// <param name="forward">Whether to search towards the end.</param>
internal sealed class GridSearch(IRowSource source, int[] columns, string text, bool forward)
{
    /// <summary>Rows read before they are searched.</summary>
    private const int ChunkRows = 1024;

    /// <summary>Characters searched in one value.</summary>
    private const int MaximumLength = 100_000;

    /// <summary>Finds the next cell, continuing at the other end of the rows.</summary>
    /// <param name="row">Current row.</param>
    /// <param name="column">Position of the current column.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>Row and column position, or null when no loaded cell contains the text.</returns>
    internal async Task<(int Row, int Column)?> FindAsync(int row, int column, CancellationToken cancellationToken)
    {
        var count = source.Count;
        var last = columns.Length - 1;
        return forward
            ? await SearchAsync(row, row + 1, column + 1, last, cancellationToken).ConfigureAwait(false)
                ?? await SearchAsync(row + 1, count, 0, last, cancellationToken).ConfigureAwait(false)
                ?? await SearchAsync(0, row, 0, last, cancellationToken).ConfigureAwait(false)
                ?? await SearchAsync(row, row + 1, 0, column, cancellationToken).ConfigureAwait(false)
            : await SearchAsync(row, row + 1, 0, column - 1, cancellationToken).ConfigureAwait(false)
                ?? await SearchAsync(0, row, 0, last, cancellationToken).ConfigureAwait(false)
                ?? await SearchAsync(row + 1, count, 0, last, cancellationToken).ConfigureAwait(false)
                ?? await SearchAsync(row, row + 1, column, last, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Searches some rows in the chosen direction.</summary>
    /// <param name="from">First row.</param>
    /// <param name="to">Row after the last one.</param>
    /// <param name="first">First column position.</param>
    /// <param name="last">Last column position.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>The cell, or null.</returns>
    private async Task<(int Row, int Column)?> SearchAsync(int from, int to, int first, int last, CancellationToken cancellationToken)
    {
        var chunk = new List<(int Index, object?[] Values)>();
        for (var done = 0; done < to - from; done += ChunkRows)
        {
            var start = forward ? from + done : Math.Max(from, to - done - ChunkRows);
            var end = forward ? Math.Min(to, start + ChunkRows) : to - done;
            chunk.Clear();
            await foreach (var entry in GridReader.SearchedAsync(source, start, end, cancellationToken).ConfigureAwait(false))
            {
                chunk.Add(entry);
            }

            if (!forward)
            {
                chunk.Reverse();
            }

            foreach (var (index, values) in chunk)
            {
                if (Match(values, first, last) is >= 0 and var column)
                {
                    return (index, column);
                }
            }
        }

        return null;
    }

    /// <summary>Searches one row in the chosen direction.</summary>
    /// <param name="values">Row.</param>
    /// <param name="first">First column position.</param>
    /// <param name="last">Last column position.</param>
    /// <returns>Position of the matching column, or -1.</returns>
    private int Match(object?[] values, int first, int last)
    {
        for (var step = 0; step <= last - first; step++)
        {
            var position = forward ? first + step : last - step;
            var column = columns[position];
            if (column < values.Length && values[column] is { } value && CellText.Format(value, MaximumLength).Contains(text, StringComparison.CurrentCultureIgnoreCase))
            {
                return position;
            }
        }

        return -1;
    }
}
