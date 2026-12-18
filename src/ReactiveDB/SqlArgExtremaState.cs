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
internal sealed class SqlArgExtremaState<T>(string operation, int limit, bool distinct, SqlOrderedValues<T>.Term[]? terms)
{
    /// <summary>Whether larger comparison values rank first.</summary>
    private readonly bool _descending = operation.Contains("MAX", StringComparison.Ordinal);

    /// <summary>Whether null arguments may win.</summary>
    private readonly bool _includeNull = operation.Contains("_NULL", StringComparison.Ordinal);

    /// <summary>Whether null comparison keys rank last.</summary>
    private readonly bool _nullsLast = operation.EndsWith("_NULLS_LAST", StringComparison.Ordinal);

    /// <summary>Best candidates in ascending selection order.</summary>
    private readonly List<Entry> _best = [];

    /// <summary>Accepted argument and comparison pairs.</summary>
    private HashSet<object?[]>? _seen;

    /// <summary>Adds one candidate while retaining at most the requested count.</summary>
    /// <param name="argument">Associated value.</param>
    /// <param name="value">Comparison value.</param>
    /// <param name="row">Input row used for local ordering.</param>
    internal void Add(object? argument, object? value, T row)
    {
        if (!Accept(argument, value))
        {
            return;
        }

        var candidate = new Entry(argument, value!, ReadKeys(row, argument));
        var capacity = Math.Max(limit, 1);
        if (_best.Count == capacity)
        {
            if (Compare(_best[^1], candidate) <= 0)
            {
                return;
            }

            _best.RemoveAt(capacity - 1);
        }

        _best.Insert(Position(candidate), candidate);
    }

    /// <summary>Returns a scalar or a detached list in extreme-first order.</summary>
    /// <returns>Selected value, list or null for no qualifying rows.</returns>
    internal object? Result()
    {
        if (_best.Count == 0)
        {
            return null;
        }

        return limit == 0 ? _best[0].Argument : _best.ConvertAll(static entry => entry.Argument).AsReadOnly();
    }

    /// <summary>Finds the first strictly worse candidate so ties retain input order.</summary>
    /// <param name="candidate">New input.</param>
    /// <returns>Stable insertion position.</returns>
    private int Position(Entry candidate)
    {
        const int halves = 2;
        if (_best.Count == 0 || Compare(_best[0], candidate) > 0)
        {
            return 0;
        }

        var lower = 1;
        var upper = _best.Count;
        while (lower < upper)
        {
            var middle = lower + ((upper - lower) / halves);
            if (Compare(_best[middle], candidate) <= 0)
            {
                lower = middle + 1;
            }
            else
            {
                upper = middle;
            }
        }

        return lower;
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
    /// <returns>Whether the pair is accepted.</returns>
    private bool Accept(object? argument, object? value) =>
        (_nullsLast || value is not null) && (argument is not null || _includeNull)
            && (!distinct || (_seen ??= new HashSet<object?[]>(SqlKeyComparer.Instance)).Add([argument, value]));

    /// <summary>Compares extrema first and then local ordering keys.</summary>
    /// <param name="left">Existing candidate.</param>
    /// <param name="right">New candidate.</param>
    /// <returns>Relative selection order.</returns>
    private int Compare(Entry left, Entry right)
    {
        var result = CompareValues(left.Value, right.Value);
        if (result != 0 || terms is null)
        {
            return result;
        }

        for (var index = 0; index < terms.Length; index++)
        {
            result = terms[index].Order.Compare(left.Keys![index], right.Keys![index]);
            if (result != 0)
            {
                return result;
            }
        }

        return 0;
    }

    /// <summary>Compares keys with optional null placement.</summary>
    /// <param name="existing">Existing key.</param>
    /// <param name="candidate">Candidate key.</param>
    /// <returns>Selection order.</returns>
    private int CompareValues(object? existing, object? candidate)
    {
        if (_nullsLast && (existing is null || candidate is null))
        {
            return (existing is null).CompareTo(candidate is null);
        }

        return _descending ? SqlComparison.Compare(candidate, existing) : SqlComparison.Compare(existing, candidate);
    }

    /// <summary>One retained candidate.</summary>
    /// <param name="Argument">Returned value.</param>
    /// <param name="Value">Comparison value.</param>
    /// <param name="Keys">Cached tie ordering keys.</param>
    private readonly record struct Entry(object? Argument, object? Value, object?[]? Keys);
}
