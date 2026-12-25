// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace ReactiveDB.UI.Data.Charts;

/// <summary>Finds the most frequent values with bounded memory. With many different values the counts are lower limits.</summary>
/// <param name="capacity">Number of different values that are counted at the same time.</param>
internal sealed class FrequentValues(int capacity)
{
    /// <summary>Rows and original value by text.</summary>
    private readonly Dictionary<string, (long Count, object? Value)> _values = [];

    /// <summary>Gets a value indicating whether the counts are lower limits.</summary>
    internal bool IsEstimate { get; private set; }

    /// <summary>Counts a value.</summary>
    /// <param name="text">Display text.</param>
    /// <param name="value">Original value.</param>
    internal void Add(string text, object? value)
    {
        if (_values.Count < capacity || _values.ContainsKey(text))
        {
            ref var entry = ref CollectionsMarshal.GetValueRefOrAddDefault(_values, text, out _);
            entry = (entry.Count + 1, value);
            return;
        }

        // Every counted value loses one row together with the new one, so that only frequent values stay.
        IsEstimate = true;
        var keys = new string[_values.Count];
        _values.Keys.CopyTo(keys, 0);
        foreach (var key in keys)
        {
            ref var entry = ref CollectionsMarshal.GetValueRefOrNullRef(_values, key);
            entry.Count--;
            if (entry.Count == 0)
            {
                _ = _values.Remove(key);
            }
        }
    }

    /// <summary>Lists the most frequent values.</summary>
    /// <param name="count">Largest number of values.</param>
    /// <returns>Values in descending order. Values that appear once are listed only when all values are known.</returns>
    internal ValueCount[] Top(int count)
    {
        var values = new List<ValueCount>(_values.Count);
        foreach (var (text, (rows, value)) in _values)
        {
            if (rows > 1 || !IsEstimate)
            {
                values.Add(new(text, rows, value));
            }
        }

        values.Sort(static (left, right) => right.Count == left.Count ? string.CompareOrdinal(left.Text, right.Text) : right.Count.CompareTo(left.Count));
        return [.. CollectionsMarshal.AsSpan(values)[..Math.Min(count, values.Count)]];
    }
}
