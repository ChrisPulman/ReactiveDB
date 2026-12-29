// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Counts retained inputs across all grouping keys for one reduction.</summary>
/// <param name="limits">Statement limits for this execution.</param>
internal sealed class SqlReductionBudget(SqlStatementLimits limits)
{
    /// <summary>Number of retained input slots.</summary>
    private int _count;

    /// <summary>Bytes held by this reduction.</summary>
    private long _bytes;

    /// <summary>Gets a value indicating whether the next key must already exist.</summary>
    private bool Full => _count == limits.BufferRows;

    /// <summary>Creates a counter only for a configured cap.</summary>
    /// <param name="limits">Captured limits.</param>
    /// <returns>Shared counter or null for unrestricted reductions.</returns>
    internal static SqlReductionBudget? Create(SqlStatementLimits limits) =>
        limits.BufferRows == int.MaxValue ? null : new(limits);

    /// <summary>Inserts a value without growing a full set for a failing row.</summary>
    /// <typeparam name="T">Input value type.</typeparam>
    /// <param name="values">Values in the current group.</param>
    /// <param name="value">Candidate after filtering and null handling.</param>
    /// <param name="budget">Counter shared by the reduction.</param>
    /// <returns>Whether the candidate is new in this group.</returns>
    internal static bool Add<T>(HashSet<T> values, T value, SqlReductionBudget? budget) =>
        budget is null ? values.Add(value) : budget.Insert(values, value);

    /// <summary>Gets a frequency counter, reserving only new keys.</summary>
    /// <typeparam name="T">Counter state.</typeparam>
    /// <param name="counts">Group frequencies.</param>
    /// <param name="key">Accepted observation.</param>
    /// <param name="budget">Counter across groups.</param>
    /// <param name="exists">Whether this group already contained the key.</param>
    /// <returns>The stored counter.</returns>
    internal static ref T Frequency<T>(Dictionary<object, T> counts, object key, SqlReductionBudget? budget, out bool exists)
        where T : struct
    {
        if (budget is not null && budget.Full && !counts.ContainsKey(key))
        {
            budget.Reserve();
        }

        ref var entry = ref CollectionsMarshal.GetValueRefOrAddDefault(counts, key, out exists);
        if (!exists)
        {
            budget?.Reserve(key);
        }

        return ref entry;
    }

    /// <summary>Charges one additional retained input before allocation.</summary>
    /// <param name="value">Retained value.</param>
    internal void Reserve(object? value = null)
    {
        limits.CheckBuffer(_count + 1L);
        _bytes += SqlRetainedInput.Charge(value);
        _count++;
    }

    /// <summary>Charges unique declared histogram boundaries before allocating counters.</summary>
    /// <param name="keys">Distinct boundaries.</param>
    internal void ReserveBins(object[] keys)
    {
        var count = keys.Length;
        limits.CheckBuffer((long)_count + count);
        _bytes += SqlRetainedInput.Charge(keys);
        _count += count;
    }

    /// <summary>Counts payloads that are not already charged by deduplication or reservoir replacement.</summary>
    /// <param name="distinct">Whether duplicate filtering already reserved this entry.</param>
    /// <param name="quantile">Optional sampling policy.</param>
    /// <param name="count">Accepted rows in this group.</param>
    /// <param name="value">Accepted input.</param>
    internal void ReserveValue(bool distinct, SqlQuantile? quantile, long count, object? value)
    {
        if (!distinct && (quantile is null || quantile.Retains(count)))
        {
            Reserve(value);
        }
    }

    /// <summary>Returns the input storage when an aggregate scan finishes.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Release() => SqlStatementLimits.Resources?.Release(_bytes);

    /// <summary>Charges only successful insertions to the reduction.</summary>
    /// <typeparam name="T">Input value type.</typeparam>
    /// <param name="values">Current group.</param>
    /// <param name="value">Candidate value.</param>
    /// <returns>Whether the set grew.</returns>
    private bool Insert<T>(HashSet<T> values, T value)
    {
        if (Full)
        {
            if (values.Contains(value))
            {
                return false;
            }

            limits.CheckBuffer(_count + 1L);
        }

        if (!values.Add(value))
        {
            return false;
        }

        _bytes += SqlRetainedInput.Charge(value);
        _count++;
        return true;
    }
}
