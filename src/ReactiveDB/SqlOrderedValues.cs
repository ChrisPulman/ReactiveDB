// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using System.Text;

namespace ReactiveDB;

/// <summary>Stores one ordered aggregate within one group, caching each evaluated key once.</summary>
/// <typeparam name="T">Input row type.</typeparam>
/// <param name="terms">Bound sort terms.</param>
/// <param name="mode">Whether the reduction selects the most frequent input.</param>
/// <param name="policy">Collation of the input, or null for its original text.</param>
internal sealed class SqlOrderedValues<T>(SqlOrderedValues<T>.Term[] terms, bool mode, SqlCollation? policy)
{
    /// <summary>Resolve ties by the input itself without retaining and sorting every row.</summary>
    private readonly SqlMode? _frequencies = mode && terms is [{ Read: null }] ? new SqlMode(terms[0].Order, policy) : null;

    /// <summary>Flat key storage shared by all rows in this aggregate.</summary>
    private readonly List<object?> _keys = [];

    /// <summary>Value and key offset, preserving insertion order for ties.</summary>
    private readonly List<(int Slot, object? Value)> _rows = [];

    /// <summary>Resolves key expressions before the first input is scanned.</summary>
    /// <param name="order">Local order clause.</param>
    /// <param name="columns">Input columns.</param>
    /// <param name="argument">Aggregate input expression.</param>
    /// <param name="distinct">Whether to restrict ordering to the aggregate input.</param>
    /// <param name="second">Second valid argument for a paired reduction.</param>
    /// <param name="outer">Enclosing lexical scope.</param>
    /// <returns>Bound ordering.</returns>
    /// <exception cref="FormatException">Empty or incompatible ordering term.</exception>
    internal static Term[] Bind(string order, Dictionary<string, Func<T, object?>> columns, string argument, bool distinct, string? second = null, SqlCorrelation? outer = null)
    {
        var parts = SqlGrammar.Split(order);
        var terms = new Term[parts.Length];
        for (var index = 0; index < parts.Length; index++)
        {
            var match = SqlGrammar.OrderTerm.Match(parts[index]);
            var key = match.Groups["key"].Value;
            var comparison = argument.Contains('\'') ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
            var reuse = key.Equals(argument, comparison);
            if (!match.Success || (distinct && !reuse && !key.Equals(second, StringComparison.OrdinalIgnoreCase)))
            {
                throw new FormatException("Expected an aggregate order key compatible with the input.");
            }

            var descending = match.Groups["direction"].Value.Equals("DESC", StringComparison.OrdinalIgnoreCase);
            var first = match.Groups["nulls"].Value.Equals("FIRST", StringComparison.OrdinalIgnoreCase);
            var read = new SqlExpression<T>(key, columns, true) { Outer = outer }.Bind();
            terms[index] = new(new(key, descending, first, SqlCollatedReader<T>.Of(read)), reuse ? null : read);
        }

        return terms;
    }

    /// <summary>Buffers collection inputs or retains the best endpoint and one scratch key.</summary>
    /// <param name="row">Source row.</param>
    /// <param name="value">Accepted argument.</param>
    /// <param name="collect">Whether all values are required.</param>
    /// <param name="last">Whether to retain the last endpoint.</param>
    /// <param name="modeBudget">Shared budget for ordered mode observations.</param>
    internal void Add(T row, object? value, bool collect, bool last, SqlReductionBudget? modeBudget = null)
    {
        if (_frequencies is not null)
        {
            _frequencies.Add(value!, modeBudget);
            return;
        }

        modeBudget?.Reserve(value);
        var slot = _keys.Count;
        foreach (var term in terms)
        {
            _keys.Add(term.Order.Validate(term.Read is null ? value : term.Read(row)));
        }

        if (collect || slot == 0)
        {
            _rows.Add((slot, value));
            return;
        }

        if ((Compare(slot, 0) > 0) == last)
        {
            var keys = CollectionsMarshal.AsSpan(_keys);
            keys[slot..].CopyTo(keys);
            _rows[0] = (0, value);
        }

        _keys.RemoveRange(slot, terms.Length);
    }

    /// <summary>Evaluates a floating-point reduction in the specified argument order.</summary>
    /// <param name="operation">Normalized reduction name.</param>
    /// <returns>Numerical result for a nonempty group.</returns>
    internal double? Number(string operation)
    {
        _rows.Sort((left, right) => Compare(left.Slot, right.Slot));
        if (SqlMoments.Supports(operation))
        {
            var moments = new SqlMoments();
            var count = 0;
            foreach (var entry in _rows)
            {
                count++;
                moments.Add(entry.Value!, count);
            }

            return moments.Result(operation, count);
        }

        if (operation == "PRODUCT")
        {
            var product = new SqlProduct();
            foreach (var entry in _rows)
            {
                product.Multiply(entry.Value!);
            }

            return product.Value;
        }

        var total = new SqlPreciseTotal();
        foreach (var entry in _rows)
        {
            total.Add(entry.Value!, operation);
        }

        return total.Result(operation, _rows.Count);
    }

    /// <summary>Visits values in stable aggregate order so ties follow the requested ordering.</summary>
    /// <returns>Most frequent value.</returns>
    internal object? Mode()
    {
        if (_frequencies is not null)
        {
            return _frequencies.Value;
        }

        _rows.Sort((left, right) => Compare(left.Slot, right.Slot));
        var mode = new SqlMode(policy: policy);
        foreach (var entry in _rows)
        {
            mode.Add(entry.Value!);
        }

        return mode.Value;
    }

    /// <summary>Finishes a stable collection or returns the selected endpoint.</summary>
    /// <param name="list">Whether the output is a list.</param>
    /// <param name="separator">Delimiter for string aggregation or null for other operations.</param>
    /// <returns>Completed value.</returns>
    internal object? Finish(bool list, string? separator)
    {
        if (!list && separator is null)
        {
            return _rows[0].Value;
        }

        _rows.Sort((left, right) => Compare(left.Slot, right.Slot));
        if (list)
        {
            return _rows.ConvertAll(static entry => entry.Value).AsReadOnly();
        }

        var result = new StringBuilder();
        foreach (var entry in _rows)
        {
            if (entry.Slot != _rows[0].Slot)
            {
                _ = result.Append(separator);
            }

            _ = result.Append(SqlMath.Text(entry.Value));
        }

        return result.ToString();
    }

    /// <summary>Visits retained values in stable order together with their original positions.</summary>
    /// <param name="visitor">Callback for each value and input position.</param>
    internal void Visit(Action<object?, int> visitor)
    {
        _rows.Sort((left, right) => Compare(left.Slot, right.Slot));
        foreach (var entry in _rows)
        {
            visitor(entry.Value, entry.Slot / terms.Length);
        }
    }

    /// <summary>Compares cached keys and breaks ties using input sequence.</summary>
    /// <param name="left">First key block.</param>
    /// <param name="right">Second key block.</param>
    /// <returns>Relative order.</returns>
    private int Compare(int left, int right)
    {
        for (var index = 0; index < terms.Length; index++)
        {
            var result = terms[index].Order.Compare(_keys[left + index], _keys[right + index]);
            if (result != 0)
            {
                return result;
            }
        }

        return left.CompareTo(right);
    }

    /// <summary>One resolved order expression.</summary>
    /// <param name="Order">Comparison rules.</param>
    /// <param name="Read">Key selector, or null to reuse the accepted input.</param>
    internal readonly record struct Term(SqlOrder Order, Func<T, object?>? Read);
}
