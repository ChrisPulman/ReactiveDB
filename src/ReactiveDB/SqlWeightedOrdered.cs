// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Retains complete pairs and evaluates them in stable local order.</summary>
/// <typeparam name="T">Input row type.</typeparam>
/// <param name="terms">Bound local ordering.</param>
/// <param name="distinct">Whether to skip repeated pairs.</param>
internal sealed class SqlWeightedOrdered<T>(SqlOrderedValues<T>.Term[] terms, bool distinct) : ISqlWeightedResult
{
    /// <summary>Values and cached ordering keys.</summary>
    private readonly SqlOrderedValues<T> _rows = new(terms, false, null);

    /// <summary>Weights in original insertion order.</summary>
    private readonly List<object> _weights = [];

    /// <inheritdoc/>
    public double Result
    {
        get
        {
            var state = new SqlWeightedAverage();
            _rows.Visit((value, index) => state.Add(value!, _weights[index], distinct));
            return state.Result;
        }
    }

    /// <summary>Adds a complete pair to the ordered buffer.</summary>
    /// <param name="row">Input row.</param>
    /// <param name="value">Value to average.</param>
    /// <param name="weight">Corresponding weight.</param>
    /// <param name="budget">Shared counter for pairs retained before ordering.</param>
    internal void Add(T row, object value, object weight, SqlReductionBudget? budget)
    {
        budget?.Reserve(new SqlReductionPair(value, weight));
        _rows.Add(row, value, true, false);
        _weights.Add(weight);
    }
}
