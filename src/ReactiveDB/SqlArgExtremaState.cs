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

        var keys = terms is null ? null : Array.ConvertAll(terms, term => term.Read is null ? argument : term.Read(row));
        var candidate = new Entry(argument, value!, keys);
        var position = 0;
        while (position < _best.Count && Compare(_best[position], candidate) <= 0)
        {
            position++;
        }

        var capacity = Math.Max(limit, 1);
        if (position >= capacity)
        {
            return;
        }

        _best.Insert(position, candidate);
        if (_best.Count > capacity)
        {
            _best.RemoveAt(capacity);
        }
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

    /// <summary>Applies null and distinct rules.</summary>
    /// <param name="argument">Associated value.</param>
    /// <param name="value">Ordering value.</param>
    /// <returns>Whether the pair is accepted.</returns>
    private bool Accept(object? argument, object? value) =>
        value is not null && (argument is not null || operation.EndsWith("_NULL", StringComparison.Ordinal))
            && (!distinct || (_seen ??= new HashSet<object?[]>(SqlKeyComparer.Instance)).Add([argument, value]));

    /// <summary>Compares extrema first and then local ordering keys.</summary>
    /// <param name="left">Existing candidate.</param>
    /// <param name="right">New candidate.</param>
    /// <returns>Relative selection order.</returns>
    private int Compare(Entry left, Entry right)
    {
        var descending = operation.Contains("MAX", StringComparison.Ordinal);
        var result = descending ? SqlComparison.Compare(right.Value, left.Value) : SqlComparison.Compare(left.Value, right.Value);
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

    /// <summary>One retained candidate.</summary>
    /// <param name="Argument">Returned value.</param>
    /// <param name="Value">Comparison value.</param>
    /// <param name="Keys">Cached tie ordering keys.</param>
    private readonly record struct Entry(object? Argument, object Value, object?[]? Keys);
}
