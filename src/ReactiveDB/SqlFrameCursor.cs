// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Tracks peer group boundaries and monotone range positions for one sorted window.</summary>
/// <param name="bounds">Frame specification.</param>
/// <param name="indices">Sorted input offsets.</param>
/// <param name="keys">Cached partition and ordering keys.</param>
/// <param name="width">Key count per row.</param>
/// <param name="order">Single ordering key for distance comparisons.</param>
/// <param name="peers">Comparison of sorted peer keys.</param>
internal sealed partial class SqlFrameCursor(SqlWindowBounds bounds, int[] indices, object?[] keys, int width, SqlOrder order, Comparison<int> peers)
{
    /// <summary>Zero-based group number of the leading edge.</summary>
    private int _lowerGroup;

    /// <summary>Zero-based group number of the trailing edge.</summary>
    private int _upperGroup;

    /// <summary>First included range position.</summary>
    private int _lower;

    /// <summary>Exclusive end range position.</summary>
    private int _upper;

    /// <summary>Shared interval of the current peer group.</summary>
    private (int Lower, int Upper) _interval;

    /// <summary>Initializes the cursor for another partition.</summary>
    /// <param name="start">First position.</param>
    internal void Reset(int start)
    {
        _lower = start;
        _upper = start;
        _lowerGroup = 0;
        _upperGroup = 0;
    }

    /// <summary>Calculates one half-open interval for the current peer group.</summary>
    /// <param name="start">Start of partition.</param>
    /// <param name="end">End of partition.</param>
    /// <param name="first">First peer.</param>
    /// <param name="after">Position following the last peer.</param>
    /// <param name="dense">One-based peer number.</param>
    /// <param name="position">Sorted row position.</param>
    /// <returns>Clipped frame bounds.</returns>
    internal (int Lower, int Upper) Resolve(int start, int end, int first, int after, long dense, int position)
    {
        if (Distances is not null)
        {
            return Variable(start, end, first, after, position, Distances(indices[position]));
        }

        if (bounds.Rows)
        {
            return bounds.ResolveRows(start, end, position);
        }

        if (position != first)
        {
            return _interval;
        }

        var lower = start;
        var upper = end;
        if (bounds.Lower != long.MinValue)
        {
            lower = Boundary(ref _lower, first, first, end, dense - 1, bounds.Lower, false);
        }

        if (bounds.Upper != long.MaxValue)
        {
            upper = Boundary(ref _upper, first, after, end, dense, bounds.Upper, true);
        }

        _interval = (lower, Math.Max(lower, upper));
        return _interval;
    }

    /// <summary>Moves a boundary forward until its ordering key reaches a threshold.</summary>
    /// <param name="cursor">Saved search position.</param>
    /// <param name="first">First peer.</param>
    /// <param name="current">Boundary for the current group.</param>
    /// <param name="end">End of partition.</param>
    /// <param name="group">Index into the peer boundary list.</param>
    /// <param name="offset">Signed offset.</param>
    /// <param name="upper">Whether to advance over equal keys.</param>
    /// <returns>Sorted index of the boundary.</returns>
    /// <exception cref="FormatException">Non-numeric ordering key.</exception>
    private int Boundary(ref int cursor, int first, int current, int end, long group, long offset, bool upper)
    {
        var calendar = upper ? bounds.UpperInterval : bounds.LowerInterval;
        if (offset == 0 && !calendar.HasValue)
        {
            return current;
        }

        if (bounds.Groups)
        {
            return MoveGroups(ref cursor, end, group + offset, upper);
        }

        var value = Key(first);
        if (value is null)
        {
            return current;
        }

        return calendar is { } interval
            ? CalendarBoundary(ref cursor, value, interval, offset, end, upper)
            : NumericBoundary(ref cursor, value, offset, end, upper);
    }

    /// <summary>Moves a numeric range boundary using exact decimal key distances.</summary>
    /// <param name="cursor">Saved position.</param>
    /// <param name="value">Current ordering key.</param>
    /// <param name="offset">Signed distance.</param>
    /// <param name="end">Partition end.</param>
    /// <param name="upper">Whether equal keys are included.</param>
    /// <returns>First position beyond the boundary search.</returns>
    /// <exception cref="FormatException">The key is not numeric.</exception>
    private int NumericBoundary(ref int cursor, object value, long offset, int end, bool upper)
    {
        if (!SqlComparison.IsNumber(value))
        {
            throw new FormatException("RANGE offsets require a numeric order key.");
        }

        var target = SqlWideMath.ToDecimal(value) + (order.Descending ? -offset : offset);
        while (cursor < end && Before(Key(cursor), target, upper))
        {
            cursor++;
        }

        return cursor;
    }

    /// <summary>Moves a calendar boundary using the same month-end rules as scalar arithmetic.</summary>
    /// <param name="cursor">Saved position.</param>
    /// <param name="value">Current ordering key.</param>
    /// <param name="interval">Calendar distance.</param>
    /// <param name="direction">Signed direction in sort order.</param>
    /// <param name="end">Partition end.</param>
    /// <param name="upper">Whether equal keys are included.</param>
    /// <returns>First position beyond the boundary search.</returns>
    /// <exception cref="FormatException">The key is not a date or timestamp.</exception>
    private int CalendarBoundary(ref int cursor, object value, Interval interval, long direction, int end, bool upper)
    {
        if (value is not (DateOnly or DateTime))
        {
            throw new FormatException("Calendar RANGE offsets require a date or timestamp order key.");
        }

        var target = SqlCalendarMath.Binary(value, interval, (direction < 0) != order.Descending ? "-" : "+");
        while (cursor < end && CalendarBefore(Key(cursor), target, upper))
        {
            cursor++;
        }

        return cursor;
    }

    /// <summary>Compares a candidate date or timestamp to the calendar threshold.</summary>
    /// <param name="key">Candidate ordering key.</param>
    /// <param name="target">Calendar threshold.</param>
    /// <param name="upper">Whether equal keys are included.</param>
    /// <returns>Whether to advance.</returns>
    private bool CalendarBefore(object? key, object target, bool upper)
    {
        if (key is null)
        {
            return order.NullsFirst;
        }

        var comparison = SqlComparison.Compare(SqlComparison.PromoteDate(key), target);
        return comparison == 0 ? upper : (comparison < 0) != order.Descending;
    }

    /// <summary>Skips whole peer groups without materializing a boundary array.</summary>
    /// <param name="cursor">Position of the next group.</param>
    /// <param name="end">Partition end.</param>
    /// <param name="target">Requested group number.</param>
    /// <param name="upper">Whether this is the trailing edge.</param>
    /// <returns>Clipped start of the requested group.</returns>
    private int MoveGroups(ref int cursor, int end, long target, bool upper)
    {
        for (ref var reached = ref (upper ? ref _upperGroup : ref _lowerGroup); reached < target && cursor < end; reached++)
        {
            var first = indices[cursor];
            cursor++;
            while (cursor < end && peers(first, indices[cursor]) == 0)
            {
                cursor++;
            }
        }

        return cursor;
    }

    /// <summary>Reads the last key of a row with a single ordering expression.</summary>
    /// <param name="position">Sorted position.</param>
    /// <returns>Cached ordering value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private object? Key(int position) => keys[((indices[position] + 1) * width) - 1];

    /// <summary>Tests a key against the current inclusive range endpoint.</summary>
    /// <param name="key">Candidate value.</param>
    /// <param name="target">Threshold in the original key domain.</param>
    /// <param name="upper">Whether to include equal keys.</param>
    /// <returns>Whether to continue advancing.</returns>
    private bool Before(object? key, decimal target, bool upper)
    {
        if (key is null)
        {
            return order.NullsFirst;
        }

        var comparison = SqlWideMath.ToDecimal(key).CompareTo(target);
        return comparison == 0 ? upper : (comparison < 0) != order.Descending;
    }
}
