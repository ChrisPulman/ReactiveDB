// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Retains the best value-associated candidates in stable order.</summary>
/// <typeparam name="T">Source row type.</typeparam>
/// <param name="operation">Function name.</param>
/// <param name="limit">Number of values, or zero for a scalar.</param>
/// <param name="distinct">Whether to deduplicate pairs.</param>
/// <param name="terms">Optional local ordering used for equal comparison values.</param>
/// <param name="compare">Order of the comparison values, or null for the default order.</param>
internal sealed class SqlArgExtremaState<T>(string operation, int limit, bool distinct, SqlOrderedValues<T>.Term[]? terms, Comparison<object?>? compare = null)
{
    /// <summary>Order of the comparison values.</summary>
    private readonly Comparison<object?> _compare = compare ?? SqlComparison.Compare;

    /// <summary>Whether larger comparison values rank first.</summary>
    private readonly bool _descending = operation.Contains("MAX", StringComparison.Ordinal);

    /// <summary>Whether null arguments may win.</summary>
    private readonly bool _includeNull = operation.Contains("_NULL", StringComparison.Ordinal);

    /// <summary>Whether null comparison keys rank last.</summary>
    private readonly bool _nullsLast = operation.EndsWith("_NULLS_LAST", StringComparison.Ordinal);

    /// <summary>Worst-first circular run, reused as a binary heap after an inversion.</summary>
    private List<Entry>? _entries;

    /// <summary>Index of the oldest winner in an improving run.</summary>
    private int _head;

    /// <summary>Whether input has broken the strictly improving order.</summary>
    private bool _heap;

    /// <summary>Scalar winner or last candidate in the improving run.</summary>
    private Entry? _scalar;

    /// <summary>Accepted input ordinal for stable ties.</summary>
    private long _ordinal;

    /// <summary>Accepted argument and comparison pairs.</summary>
    private HashSet<SqlReductionPair>? _seen;

    /// <summary>Adds one candidate while retaining at most the requested count.</summary>
    /// <param name="argument">Associated value.</param>
    /// <param name="value">Comparison value.</param>
    /// <param name="row">Input row used for local ordering.</param>
    /// <param name="budget">Retained input counter shared across groups.</param>
    internal void Add(object? argument, object? value, T row, SqlReductionBudget? budget = null)
    {
        if (!Accept(argument, value, budget))
        {
            return;
        }

        var candidate = new Entry(argument, value!, ReadKeys(row, argument), _ordinal);
        _ordinal++;
        if (limit == 0)
        {
            if (_scalar is not { } current || Compare(candidate, current) < 0)
            {
                _scalar = candidate;
            }

            return;
        }

        const int initialSize = 8;
#if NET11_0_OR_GREATER
        _entries ??= [with(Math.Min(limit, initialSize))];
#else
        _entries ??= new(Math.Min(limit, initialSize));
#endif
        if (!_heap && (_scalar is not { } last || Compare(candidate, last) < 0))
        {
            Append(candidate);
            return;
        }

        Offer(candidate);
    }

    /// <summary>Returns a scalar or a detached list in extreme-first order.</summary>
    /// <returns>Selected value, list or null for no qualifying rows.</returns>
    internal object? Result()
    {
        if (_entries is null)
        {
            return _scalar?.Argument;
        }

        // Worst-first sorted order also satisfies the heap invariant for subsequent additions.
        if (_heap)
        {
            _entries.Sort((first, next) => Compare(next, first));
        }

        var result = new object?[_entries.Count];
        var index = _head;
        for (var position = result.Length - 1; position >= 0; position--)
        {
            result[position] = _entries[index].Argument;
            index = Next(index);
        }

        return Array.AsReadOnly(result);
    }

    /// <summary>Returns the next position in the circular run.</summary>
    /// <param name="index">Current position.</param>
    /// <returns>Wrapped successor.</returns>
    private int Next(int index) => index + 1 == _entries!.Count ? 0 : index + 1;

    /// <summary>Appends a strictly better winner without shifting existing entries.</summary>
    /// <param name="candidate">New leading candidate.</param>
    private void Append(in Entry candidate)
    {
        if (_entries!.Count == limit)
        {
            _entries[_head] = candidate;
            _head = Next(_head);
        }
        else
        {
            Grow(candidate);
        }

        _scalar = candidate;
    }

    /// <summary>Skips an intermediate resize once the budget is within four times the populated size.</summary>
    /// <param name="candidate">Entry appended to the backing store.</param>
    private void Grow(in Entry candidate)
    {
        const int growth = 4;
        if (_entries!.Count == _entries.Capacity && limit <= (long)_entries.Count * growth)
        {
            _entries.Capacity = limit;
        }

        _entries.Add(candidate);
    }

    /// <summary>Reuses the improving run as a worst-first heap and offers a new candidate.</summary>
    /// <param name="candidate">Candidate to rank.</param>
    private void Offer(in Entry candidate)
    {
        if (_head != 0)
        {
            _entries!.Reverse(0, _head);
            _entries.Reverse(_head, _entries.Count - _head);
            _entries.Reverse();
            _head = 0;
        }

        _heap = true;
        _scalar = null;
        if (_entries!.Count < limit)
        {
            Insert(candidate);
        }
        else if (Compare(candidate, _entries[0]) < 0)
        {
            ReplaceWorst(candidate);
        }
    }

    /// <summary>Moves a new candidate up until its parent ranks no better.</summary>
    /// <param name="candidate">Entry to insert.</param>
    private void Insert(in Entry candidate)
    {
        const int fanout = 2;
        var index = _entries!.Count;
        Grow(candidate);
        while (index > 0)
        {
            var parent = (index - 1) / fanout;
            if (Compare(_entries[parent], candidate) >= 0)
            {
                break;
            }

            _entries[index] = _entries[parent];
            index = parent;
        }

        _entries[index] = candidate;
    }

    /// <summary>Restores heap order after discarding the worst winner.</summary>
    /// <param name="candidate">New winner.</param>
    private void ReplaceWorst(in Entry candidate)
    {
        const int fanout = 2;
        var index = 0;
        var count = _entries!.Count;
        while (index < count / fanout)
        {
            var child = (index * fanout) + 1;
            if (child + 1 < count && Compare(_entries[child], _entries[child + 1]) < 0)
            {
                child++;
            }

            if (Compare(candidate, _entries[child]) >= 0)
            {
                break;
            }

            _entries[index] = _entries[child];
            index = child;
        }

        _entries[index] = candidate;
    }

    /// <summary>Evaluates local sort keys only when an ordering was requested.</summary>
    /// <param name="row">Current row.</param>
    /// <param name="argument">Already evaluated argument.</param>
    /// <returns>Keys for tie breaking.</returns>
    private object?[]? ReadKeys(T row, object? argument)
    {
        if (terms is null)
        {
            return null;
        }

        var keys = new object?[terms.Length];
        for (var index = 0; index < terms.Length; index++)
        {
            keys[index] = terms[index].Read is { } read ? read(row) : argument;
        }

        return keys;
    }

    /// <summary>Applies null and distinct rules.</summary>
    /// <param name="argument">Associated value.</param>
    /// <param name="value">Ordering value.</param>
    /// <param name="budget">Retained input counter shared across groups.</param>
    /// <returns>Whether the pair is accepted.</returns>
    private bool Accept(object? argument, object? value, SqlReductionBudget? budget)
    {
        if ((!_nullsLast && value is null) || (argument is null && !_includeNull))
        {
            return false;
        }

        if (distinct)
        {
            return SqlReductionBudget.Add(_seen ??= [], new(argument, value), budget);
        }

        if (_ordinal < limit)
        {
            budget?.Reserve(new SqlReductionPair(argument, value));
        }

        return true;
    }

    /// <summary>Compares extrema first and then local ordering keys.</summary>
    /// <param name="left">Existing candidate.</param>
    /// <param name="right">New candidate.</param>
    /// <returns>Relative selection order.</returns>
    private int Compare(in Entry left, in Entry right)
    {
        var result = CompareValues(left.Value, right.Value);
        if (result != 0 || terms is null)
        {
            return result != 0 ? result : left.Ordinal.CompareTo(right.Ordinal);
        }

        for (var index = 0; index < terms.Length; index++)
        {
            result = terms[index].Order.Compare(left.Keys![index], right.Keys![index]);
            if (result != 0)
            {
                return result;
            }
        }

        return left.Ordinal.CompareTo(right.Ordinal);
    }

    /// <summary>Compares keys with optional null placement.</summary>
    /// <param name="existing">Existing key.</param>
    /// <param name="candidate">Candidate key.</param>
    /// <returns>Selection order.</returns>
    private int CompareValues(object? existing, object? candidate)
    {
        if (existing is int x && candidate is int y)
        {
            return _descending ? y.CompareTo(x) : x.CompareTo(y);
        }

        if (existing is long a && candidate is long b)
        {
            return _descending ? b.CompareTo(a) : a.CompareTo(b);
        }

        return CompareOther(existing, candidate);
    }

    /// <summary>Handles mixed types and optional null placement.</summary>
    /// <param name="existing">Existing key.</param>
    /// <param name="candidate">Candidate key.</param>
    /// <returns>Selection order.</returns>
    private int CompareOther(object? existing, object? candidate)
    {
        if (_nullsLast && (existing is null || candidate is null))
        {
            return (existing is null).CompareTo(candidate is null);
        }

        return _descending ? _compare(candidate, existing) : _compare(existing, candidate);
    }

    /// <summary>One retained candidate.</summary>
    /// <param name="Argument">Returned value.</param>
    /// <param name="Value">Comparison value.</param>
    /// <param name="Keys">Cached tie ordering keys.</param>
    /// <param name="Ordinal">Stable accepted input position.</param>
    private readonly record struct Entry(object? Argument, object? Value, object?[]? Keys, long Ordinal);
}
