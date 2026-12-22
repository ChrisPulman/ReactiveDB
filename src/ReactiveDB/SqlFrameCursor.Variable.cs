// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Resolves frame edges which can move in either direction.</summary>
internal sealed partial class SqlFrameCursor
{
    /// <summary>Gets or sets the per-row displacement reader.</summary>
    internal Func<int, (SqlFrameDistance Lower, SqlFrameDistance Upper)>? Distances { get; set; }

    /// <summary>Gets or sets the peer index for variable GROUPS frames.</summary>
    internal SqlWindowPeerIndex? PeerIndex { get; set; }

    /// <summary>Resolves endpoints independently for each peer.</summary>
    /// <param name="start">Partition start.</param>
    /// <param name="end">Exclusive partition end.</param>
    /// <param name="first">First peer.</param>
    /// <param name="after">Exclusive peer end.</param>
    /// <param name="position">Current row.</param>
    /// <param name="edges">Evaluated frame offsets.</param>
    /// <returns>Clipped half-open frame.</returns>
    private (int Lower, int Upper) Variable(int start, int end, int first, int after, int position, (SqlFrameDistance Lower, SqlFrameDistance Upper) edges)
    {
        if (bounds.Rows)
        {
            var current = bounds with { Lower = (long)edges.Lower.Offset, Upper = (long)edges.Upper.Offset };
            return current.ResolveRows(start, end, position);
        }

        var lower = bounds.Lower == long.MinValue ? start : Locate(start, end, first, first, edges.Lower, false);
        var upper = bounds.Upper == long.MaxValue ? end : Locate(start, end, first, after, edges.Upper, true);
        return (lower, Math.Max(lower, upper));
    }

    /// <summary>Finds a peer-group boundary or an inclusive range threshold.</summary>
    /// <param name="start">Partition start.</param>
    /// <param name="end">Exclusive partition end.</param>
    /// <param name="first">First peer.</param>
    /// <param name="current">Current peer edge.</param>
    /// <param name="edge">Displacement.</param>
    /// <param name="upper">Whether equal keys are included.</param>
    /// <returns>Absolute boundary index.</returns>
    /// <exception cref="FormatException">Incompatible ordering key.</exception>
    private int Locate(int start, int end, int first, int current, in SqlFrameDistance edge, bool upper)
    {
        if (PeerIndex is { } groups)
        {
            return groups.Boundary(first, start, end, (long)edge.Offset, upper);
        }

        var value = Key(first);
        if (edge.Offset == 0 || value is null)
        {
            return current;
        }

        if (edge.Calendar is { } interval)
        {
            if (value is not (DateOnly or DateTime))
            {
                throw new FormatException("Calendar RANGE offsets require a date or timestamp order key.");
            }

            var target = SqlCalendarMath.Binary(value, interval, (edge.Offset < 0) != order.Descending ? "-" : "+");
            return Search(start, end, upper, 0, target);
        }

        if (!SqlComparison.IsNumber(value))
        {
            throw new FormatException("RANGE offsets require a numeric order key.");
        }

        var threshold = SqlWideMath.ToDecimal(value) + (order.Descending ? -edge.Offset : edge.Offset);
        return Search(start, end, upper, threshold, null);
    }

    /// <summary>Searches the current partition without relying on the previous row's offset.</summary>
    /// <param name="start">First candidate.</param>
    /// <param name="end">Exclusive end.</param>
    /// <param name="upper">Whether to advance over equal keys.</param>
    /// <param name="threshold">Numeric threshold.</param>
    /// <param name="calendar">Optional calendar threshold.</param>
    /// <returns>Insertion position in sort order.</returns>
    private int Search(int start, int end, bool upper, decimal threshold, object? calendar)
    {
        while (start < end)
        {
            var middle = start + ((end - start) >> 1);
            var key = Key(middle);
            if (calendar is null ? Before(key, threshold, upper) : CalendarBefore(key, calendar, upper))
            {
                start = middle + 1;
            }
            else
            {
                end = middle;
            }
        }

        return start;
    }
}
