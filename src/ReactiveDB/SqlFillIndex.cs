// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Execution-local cached samples and sorted partition anchors.</summary>
/// <typeparam name="T">Source row.</typeparam>
/// <param name="value">Sample accessor.</param>
/// <param name="order">Coordinate accessor.</param>
/// <param name="token">Execution cancellation.</param>
internal sealed class SqlFillIndex<T>(Func<T, object?> value, Func<T, object?> order, CancellationToken token)
{
    /// <summary>Cached partition start.</summary>
    private int _start = -1;

    /// <summary>Original samples.</summary>
    private object?[] _values = [];

    /// <summary>Cached coordinates.</summary>
    private decimal?[] _coordinates = [];

    /// <summary>Distinct ordered anchors.</summary>
    private int[] _anchors = [];

    /// <summary>Count of distinct coordinates in the reusable prefix.</summary>
    private int _count;

    /// <summary>Evaluates one position with binary anchor lookup.</summary>
    /// <param name="frame">Current frame.</param>
    /// <returns>Original or filled sample.</returns>
    internal object? Evaluate(in SqlWindowCall<T>.Frame frame)
    {
        token.ThrowIfCancellationRequested();
        if (_start != frame.Start)
        {
            Prepare(frame);
        }

        var position = frame.Position - frame.Start;
        if (_values[position] is { } original)
        {
            return original;
        }

        if (_coordinates[position] is not { } x || _count <= 1)
        {
            return null;
        }

        var lower = 0;
        var upper = _count;
        while (lower < upper)
        {
            var middle = lower + ((upper - lower) >> 1);
            if (_coordinates[_anchors[middle]] <= x)
            {
                lower = middle + 1;
            }
            else
            {
                upper = middle;
            }
        }

        var right = Math.Clamp(lower, 1, _count - 1);
        var a = _anchors[right - 1];
        var b = _anchors[right];
        if (_coordinates[a] == x)
        {
            return _values[a];
        }

        return _coordinates[b] == x
            ? _values[b]
            : new SqlFillValue(x, _coordinates[a]!.Value, _coordinates[b]!.Value).Interpolate(_values[a]!, _values[b]!);
    }

    /// <summary>Evaluates each input expression once and sorts distinct anchors.</summary>
    /// <param name="frame">Partition bounds.</param>
    private void Prepare(in SqlWindowCall<T>.Frame frame)
    {
        var length = frame.End - frame.Start;
        _values = new object?[length];
        _coordinates = new decimal?[length];
        var anchors = new int[length];
        var count = 0;
        var ascending = true;
        decimal? previous = null;
        for (var i = 0; i < length; i++)
        {
            token.ThrowIfCancellationRequested();
            var row = frame.At(frame.Start + i);
            var sample = value(row);
            _values[i] = sample;
            if (order(row) is not { } key)
            {
                continue;
            }

            var coordinate = SqlFillCoordinate.Read(key);
            _coordinates[i] = coordinate;
            if (sample is null)
            {
                continue;
            }

            if (previous > coordinate)
            {
                ascending = false;
            }

            previous = coordinate;
            anchors[count] = i;
            count++;
        }

        if (!ascending)
        {
            Array.Resize(ref anchors, count);
            AsyncWork.Sort(anchors, Compare, token);
        }

        var distinct = 0;
        for (var i = 0; i < count; i++)
        {
            token.ThrowIfCancellationRequested();
            if (distinct != 0 && _coordinates[anchors[i]] == _coordinates[anchors[distinct - 1]])
            {
                continue;
            }

            anchors[distinct] = anchors[i];
            distinct++;
        }

        _count = distinct;
        _anchors = anchors;
        _start = frame.Start;
    }

    /// <summary>Breaks coordinate ties by partition position to retain the first sample.</summary>
    /// <param name="left">First position.</param>
    /// <param name="right">Second position.</param>
    /// <returns>Stable anchor order.</returns>
    private int Compare(int left, int right)
    {
        var comparison = _coordinates[left]!.Value.CompareTo(_coordinates[right]!.Value);
        return comparison != 0 ? comparison : left.CompareTo(right);
    }
}
