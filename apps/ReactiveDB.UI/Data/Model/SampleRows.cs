// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Model;

/// <summary>Makes rows for a table.</summary>
internal sealed class SampleRows
{
    /// <summary>Attempts to find a row whose keys are not in use.</summary>
    private const int Attempts = 500;

    /// <summary>Rows between two looks at the cancellation.</summary>
    private const int CheckRows = 256;

    /// <summary>Generators, or null for columns that the source fills.</summary>
    private readonly SampleGenerator?[] _generators;

    /// <summary>The filled table.</summary>
    private readonly SampleTable _table;

    /// <summary>Keys that need a check.</summary>
    private readonly List<SampleKey> _keys;

    /// <summary>Initializes a new instance of the <see cref="SampleRows"/> class.</summary>
    /// <param name="table">Table.</param>
    /// <param name="rules">Rules in the order of the columns.</param>
    /// <param name="selection">Selection of values. Another number makes other rows.</param>
    /// <exception cref="InputException">A rule is wrong.</exception>
    internal SampleRows(SampleTable table, IReadOnlyList<SampleRule> rules, int selection)
    {
        _table = table;
        _generators = new SampleGenerator?[rules.Count];
        for (var index = 0; index < rules.Count; index++)
        {
            var (column, rule) = (table.Columns[index], rules[index]);
            if (column.IsRequired && (rule.Kind is SampleKind.Empty || rule.EmptyShare > 0))
            {
                throw new InputException($"{column.Column.Name}: every row needs a value.");
            }

            _generators[index] = rule.Kind is SampleKind.Default ? null : new(column, rule, selection, index);
        }

        Columns = Filled(table.Columns);
        _ = Columns.Count == 0 ? throw new InputException("Choose values for at least one column.") : Columns.Count;
        _keys = Checked();
    }

    /// <summary>Gets the columns that get values.</summary>
    internal IReadOnlyList<SampleColumn> Columns { get; }

    /// <summary>Makes rows.</summary>
    /// <param name="count">Number of rows.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Rows with the values of <see cref="Columns"/>.</returns>
    internal RowShape Create(long count, CancellationToken cancellationToken)
    {
        var columns = Columns;
        return new(SqlList.Map(columns, static column => column.Column.Name), SqlList.Map(columns, static column => SampleValue.TypeOf(column.Shape)), CreateAsync(count, cancellationToken));
    }

    /// <summary>Makes rows one after the other.</summary>
    /// <param name="count">Number of rows.</param>
    /// <returns>Rows with the values of <see cref="Columns"/>.</returns>
    /// <exception cref="InputException">There are not enough different values for a key.</exception>
    internal IEnumerable<object?[]> Create(long count)
    {
        Require(count);
        return Make(count);
    }

    /// <summary>Checks that unique references have enough rows to refer to.</summary>
    /// <param name="count">Number of rows.</param>
    /// <exception cref="InputException">There are fewer referenced rows.</exception>
    internal void Require(long count)
    {
        for (var index = 0; index < _generators.Length; index++)
        {
            var column = _table.Columns[index];
            if (_generators[index] is not { IsReference: true, IsDistinct: true } || count <= column.Parents.Count)
            {
                continue;
            }

            var rows = StatusText.Rows(column.Parents.Count);
            throw new InputException($"{column.Column.Name}: only {rows} of {column.ReferenceName} can be used, and each only once. Add at most {rows}.");
        }
    }

    /// <summary>Makes rows one after the other.</summary>
    /// <param name="count">Number of rows.</param>
    /// <returns>Rows with the values of <see cref="Columns"/>.</returns>
    /// <exception cref="InputException">There are not enough different values for a key.</exception>
    private IEnumerable<object?[]> Make(long count)
    {
        var used = _keys.ConvertAll(static _ => new HashSet<string>());
        for (long row = 0; row < count; row++)
        {
            yield return Create(row, used);
        }
    }

    /// <summary>Makes rows for a consumer that waits.</summary>
    /// <param name="count">Number of rows.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>The rows.</returns>
    private async IAsyncEnumerable<object?[]> CreateAsync(long count, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var number = 0;
        foreach (var row in Create(count))
        {
            number++;
            if (number % CheckRows == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await Task.Yield();
            }

            yield return row;
        }
    }

    /// <summary>Lists the keys whose values can appear twice.</summary>
    /// <returns>The keys.</returns>
    private List<SampleKey> Checked()
    {
        var keys = new List<SampleKey>();
        foreach (var key in _table.Keys)
        {
            var isSafe = false;
            foreach (var column in key.Columns)
            {
                isSafe |= _generators[column]?.IsDistinct ?? true;
            }

            if (!isSafe)
            {
                keys.Add(key);
            }
        }

        return keys;
    }

    /// <summary>Makes a row whose keys are not in use.</summary>
    /// <param name="row">Row number.</param>
    /// <param name="used">Values of each key in the new rows. Those of this row are added.</param>
    /// <returns>Values of the filled columns.</returns>
    /// <exception cref="InputException">There are not enough different values for a key.</exception>
    private object?[] Create(long row, List<HashSet<string>> used)
    {
        var taken = 0;
        for (var attempt = 0; attempt < Attempts; attempt++)
        {
            var values = new object?[_generators.Length];
            for (var index = 0; index < values.Length; index++)
            {
                values[index] = _generators[index]?.Value(row, attempt);
            }

            taken = Reserve(values, used);
            if (taken < 0)
            {
                return Filled(values);
            }
        }

        var names = SqlList.Join(_keys[taken].Columns, column => _table.Columns[column].Column.Name);
        throw new InputException($"There are not enough different values for {names}. No unused one was found for row {row + 1:N0}. Add fewer rows or choose other values.");
    }

    /// <summary>Marks the keys of a row as used.</summary>
    /// <param name="values">Values of all columns.</param>
    /// <param name="used">Values of each key in the new rows.</param>
    /// <returns>Position of a key that is in use, or -1 when all keys of the row were free.</returns>
    private int Reserve(object?[] values, List<HashSet<string>> used)
    {
        var keys = new string?[_keys.Count];
        for (var index = 0; index < keys.Length; index++)
        {
            keys[index] = SampleKey.Write(SqlList.Map(_keys[index].Columns, column => values[column]));
            if (keys[index] is { } key && (used[index].Contains(key) || _keys[index].Used.Contains(key)))
            {
                return index;
            }
        }

        for (var index = 0; index < keys.Length; index++)
        {
            _ = keys[index] is { } key && used[index].Add(key);
        }

        return -1;
    }

    /// <summary>Removes the columns that the source fills.</summary>
    /// <typeparam name="T">Column or value.</typeparam>
    /// <param name="values">Items of all columns.</param>
    /// <returns>Items of the filled columns.</returns>
    private T[] Filled<T>(IReadOnlyList<T> values)
    {
        var filled = new List<T>(values.Count);
        for (var index = 0; index < values.Count; index++)
        {
            if (_generators[index] is not null)
            {
                filled.Add(values[index]);
            }
        }

        return [.. filled];
    }
}
