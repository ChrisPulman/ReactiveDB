// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Results;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Views;

/// <summary>Statistics of the selected cells.</summary>
/// <param name="Cells">Number of cells that were read.</param>
/// <param name="Values">Cells that are not null.</param>
/// <param name="Numbers">Cells with a number.</param>
/// <param name="Sum">Sum of the numbers.</param>
/// <param name="Minimum">Smallest number.</param>
/// <param name="Maximum">Largest number.</param>
/// <param name="IsPartial">Whether the selection has more cells than were read.</param>
internal sealed record GridSummary(long Cells, long Values, long Numbers, GridNumber Sum, GridNumber Minimum, GridNumber Maximum, bool IsPartial)
{
    /// <summary>Most cells read for one summary.</summary>
    internal const long MaximumCells = 1_000_000;

    /// <summary>Gets the average of the numbers.</summary>
    internal GridNumber Average => Numbers == 0 ? default : Sum.Over(Numbers);

    /// <summary>Gets one line for a status bar.</summary>
    internal string Text
    {
        get
        {
            var scope = $"{(IsPartial ? "First " : string.Empty)}{StatusText.Count(Cells, "cell")}{(Values == Cells ? string.Empty : $", {Values:N0} not null")}";
            return Numbers == 0 ? scope : $"{scope}, sum {Sum}, average {Average}, minimum {Minimum}, maximum {Maximum}";
        }
    }

    /// <summary>Reads the selected cells, or the first ones of a very large selection.</summary>
    /// <param name="source">Rows.</param>
    /// <param name="range">Selected rows.</param>
    /// <param name="columns">Selected columns of the result.</param>
    /// <param name="cancellationToken">Stops reading.</param>
    /// <returns>The statistics.</returns>
    internal static async Task<GridSummary> ReadAsync(IRowSource source, GridRange range, int[] columns, CancellationToken cancellationToken)
    {
        var selected = Math.Max(0, Math.Min(range.Bottom + 1L, source.Count) - range.Top);
        var rows = Math.Min(selected, Limit(source, columns.Length));
        var totals = new GridTotals();
        await foreach (var values in source.ScanAsync(range.Top, (int)(range.Top + rows), cancellationToken).ConfigureAwait(false))
        {
            foreach (var column in columns)
            {
                totals.Add(column < values.Length ? values[column] : null);
            }
        }

        return totals.Summarize(rows < selected);
    }

    /// <summary>Limits the rows of one summary.</summary>
    /// <param name="source">Rows.</param>
    /// <param name="columns">Number of selected columns.</param>
    /// <returns>Most rows to read.</returns>
    private static long Limit(IRowSource source, int columns)
    {
        var rows = Math.Max(1, MaximumCells / Math.Max(1, columns));
        return source.IsLocal ? rows : Math.Min(rows, GridReader.MaximumRequested);
    }
}
