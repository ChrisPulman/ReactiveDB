// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Payload = ReactiveDB.SqlAggregate<System.Collections.Generic.IReadOnlyDictionary<string, object?>>.Payload;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Builds output columns from the Cartesian product of pivot categories.</summary>
internal sealed class SqlPivotLayout
{
    /// <summary>Maximum number of generated columns.</summary>
    private const int MaximumColumns = 100_000;

    /// <summary>Axis values in output order.</summary>
    private readonly object?[][] _cells;

    /// <summary>Shared name index.</summary>
    private readonly Dictionary<string, int> _positions;

    /// <summary>Initializes a new instance of the <see cref="SqlPivotLayout"/> class.</summary>
    /// <param name="groups">Retained fields.</param>
    /// <param name="axes">Ordered category domains.</param>
    /// <param name="suffixes">Measure labels.</param>
    /// <exception cref="FormatException">Oversized output.</exception>
    internal SqlPivotLayout(string[] groups, SqlPivotAxis[] axes, string[] suffixes)
    {
        var domains = Array.ConvertAll(axes, static axis => axis.Categories());
        var count = 1;
        foreach (var domain in domains)
        {
            if ((long)count * domain.Length * suffixes.Length > MaximumColumns)
            {
                throw new FormatException("Too many generated PIVOT columns.");
            }

            count *= domain.Length;
        }

        _cells = new object?[count][];
        var names = new Dictionary<string, int>(groups.Length + (count * suffixes.Length), StringComparer.OrdinalIgnoreCase);
        _positions = names;
        foreach (var name in groups)
        {
            names.Add(name, names.Count);
        }

        var labels = new string[axes.Length];
        for (var i = 0; i < count; i++)
        {
            var key = domains.Length == 1 ? domains[0][i].Key : new object?[axes.Length];
            var number = i;
            for (var position = domains.Length - 1; position >= 0; position--)
            {
                var domain = domains[position];
                var category = domain[number % domain.Length];
                number /= domain.Length;
                if (domains.Length != 1)
                {
                    key[position] = category;
                }

                labels[position] = category.Label;
            }

            _cells[i] = key;
            var prefix = string.Join('_', labels);
            foreach (var suffix in suffixes)
            {
                Add(prefix + suffix);
            }
        }

        Names = [.. names.Keys];
    }

    /// <summary>Gets the result schema in projection order.</summary>
    internal string[] Names { get; }

    /// <summary>Completes each measure using the empty aggregate for missing cells.</summary>
    /// <param name="group">Grouping key.</param>
    /// <param name="cells">Observed measurements.</param>
    /// <param name="empty">Initial aggregate states.</param>
    /// <returns>One wide row.</returns>
    internal Row Project(object?[] group, Dictionary<object?[], Payload[]> cells, Payload[] empty)
    {
        var values = new object?[Names.Length];
        group.CopyTo(values, 0);
        var position = group.Length;
        foreach (var key in _cells)
        {
            var measures = cells.TryGetValue(key, out var state) ? state : empty;
            foreach (ref readonly var measure in measures.AsSpan())
            {
                values[position] = measure.Result();
                position++;
            }
        }

        return new SqlOutputRow(_positions, values);
    }

    /// <summary>Numbers colliding column labels.</summary>
    /// <param name="name">Generated name.</param>
    private void Add(string name)
    {
        var candidate = name;
        var suffix = 1;
        while (!_positions.TryAdd(candidate, _positions.Count))
        {
            candidate = $"{name}_{suffix}";
            suffix++;
        }
    }
}
