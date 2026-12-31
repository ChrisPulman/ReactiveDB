// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Tracks frequencies and first appearances to resolve mode ties.</summary>
/// <param name="order">Optional ordering of the input value for tied frequencies.</param>
/// <param name="policy">Optional collation that joins spellings into one value.</param>
internal sealed class SqlMode(SqlOrder? order = null, SqlCollation? policy = null)
{
    /// <summary>Numeric and nested list equality shared by all groups.</summary>
    private static readonly SqlJoinKeys Comparer = new([], false);

    /// <summary>One entry per distinct non-null SQL value.</summary>
    private readonly Dictionary<object, (long Count, int First)> _counts =
#if NET11_0_OR_GREATER
        [with((IEqualityComparer<object>?)policy ?? Comparer)];
#else
        new((IEqualityComparer<object>?)policy ?? Comparer);
#endif

    /// <summary>First spelling of each value, or null when equal values have one spelling.</summary>
    private readonly HashSet<object>? _spellings = policy is null ? null : new HashSet<object>(policy);

    /// <summary>Current winning frequency.</summary>
    private long _maximum;

    /// <summary>First appearance of the winning value.</summary>
    private int _first;

    /// <summary>Gets the most frequent input, using first appearance unless ordered.</summary>
    internal object? Value { get; private set; }

    /// <summary>Records one non-null input.</summary>
    /// <param name="value">Accepted cell.</param>
    /// <param name="budget">Counter shared by groups in a scan.</param>
    internal void Add(object value, SqlReductionBudget? budget = null)
    {
        if (_spellings?.Add(value) == false && _spellings.TryGetValue(value, out var first))
        {
            value = first;
        }

        ref var entry = ref SqlReductionBudget.Frequency(_counts, value, budget, out var exists);
        if (!exists)
        {
            entry.First = _counts.Count;
        }

        entry.Count++;
        if (entry.Count < _maximum || (entry.Count == _maximum
            && (order is { } key ? key.Compare(value, Value) >= 0 : entry.First >= _first)))
        {
            return;
        }

        Value = value;
        _first = entry.First;
        _maximum = entry.Count;
    }
}
