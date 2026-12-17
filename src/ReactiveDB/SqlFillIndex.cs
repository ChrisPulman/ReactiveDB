// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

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
    private KeyValuePair<decimal, object>[] _anchors = [];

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

        if (_coordinates[position] is not { } x || _anchors.Length <= 1)
        {
            return null;
        }

        var lower = 0;
        var upper = _anchors.Length;
        while (lower < upper)
        {
            var middle = lower + ((upper - lower) >> 1);
            if (_anchors[middle].Key <= x)
            {
                lower = middle + 1;
            }
            else
            {
                upper = middle;
            }
        }

        var right = Math.Clamp(lower, 1, _anchors.Length - 1);
        var a = _anchors[right - 1];
        var b = _anchors[right];
        var y = Convert.ToDecimal(a.Value, CultureInfo.InvariantCulture);
        var result = y + ((Convert.ToDecimal(b.Value, CultureInfo.InvariantCulture) - y) * ((x - a.Key) / (b.Key - a.Key)));
        return Convert.ChangeType(result, a.Value.GetType(), CultureInfo.InvariantCulture);
    }

    /// <summary>Evaluates each input expression once and sorts distinct anchors.</summary>
    /// <param name="frame">Partition bounds.</param>
    private void Prepare(in SqlWindowCall<T>.Frame frame)
    {
        var length = frame.End - frame.Start;
        _values = new object?[length];
        _coordinates = new decimal?[length];
        var anchors = new SortedDictionary<decimal, object>();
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
            if (sample is not null)
            {
                _ = anchors.TryAdd(coordinate, sample);
            }
        }

        _anchors = new KeyValuePair<decimal, object>[anchors.Count];
        anchors.CopyTo(_anchors, 0);
        _start = frame.Start;
    }
}
