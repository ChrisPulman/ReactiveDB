// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Text;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>A ReactiveDB statement whose values are bound instead of written into the text.</summary>
/// <param name="text">Start of the statement.</param>
internal sealed class BoundStatement(string text)
{
    /// <summary>Statement text with a marker for each value.</summary>
    private readonly StringBuilder _text = new(text);

    /// <summary>Values in marker order.</summary>
    private readonly List<object?> _values = [];

    /// <summary>Appends SQL.</summary>
    /// <param name="sql">Trusted SQL.</param>
    /// <returns>The same statement.</returns>
    internal BoundStatement Append(string sql)
    {
        _ = _text.Append(sql);
        return this;
    }

    /// <summary>Appends names.</summary>
    /// <param name="columns">Columns.</param>
    /// <param name="format">Formats one name.</param>
    /// <returns>The same statement.</returns>
    internal BoundStatement AppendList(IReadOnlyList<ColumnModel> columns, Func<string, string> format)
    {
        for (var index = 0; index < columns.Count; index++)
        {
            _ = _text.Append(index == 0 ? string.Empty : ", ").Append(format(columns[index].Name));
        }

        return this;
    }

    /// <summary>Appends a value.</summary>
    /// <param name="value">Scalar, nested value, null or default.</param>
    /// <returns>The same statement.</returns>
    /// <exception cref="NotSupportedException">The value has a type that only SQL can write.</exception>
    internal BoundStatement AppendValue(object? value)
    {
        switch (value)
        {
            case null:
            {
                return Append("NULL");
            }

            case DefaultValue:
            {
                return Append("DEFAULT");
            }

            case byte[] bytes:
            {
                _values.Add(Convert.ToHexString(bytes));
                return Append("unhex(?)");
            }

            case IEnumerable items and not string:
            {
                return AppendNested(items);
            }

            default:
            {
                _values.Add(value);
                return Append("?");
            }
        }
    }

    /// <summary>Appends rows of values in parentheses.</summary>
    /// <param name="rows">Rows with the same number of values.</param>
    /// <returns>The same statement.</returns>
    internal BoundStatement AppendRows(IReadOnlyList<object?[]> rows)
    {
        for (var row = 0; row < rows.Count; row++)
        {
            _ = Append(row == 0 ? "(" : ", (");
            for (var index = 0; index < rows[row].Length; index++)
            {
                _ = Append(index == 0 ? string.Empty : ", ").AppendValue(rows[row][index]);
            }

            _ = Append(")");
        }

        return this;
    }

    /// <summary>Runs the statement in a transaction. A failure leaves the transaction as it was before the statement.</summary>
    /// <param name="transaction">Transaction.</param>
    /// <param name="cancellationToken">Stops the statement.</param>
    /// <returns>Affected rows.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal ValueTask<long> ExecuteAsync(DatabaseTransaction transaction, CancellationToken cancellationToken) =>
        SqlParameters.Prepare(_text.ToString()).Bind([.. _values]).ExecuteAsync(transaction, cancellationToken);

    /// <summary>Runs the statement as a query in a transaction.</summary>
    /// <param name="transaction">Transaction.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>Named rows.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Query(DatabaseTransaction transaction, CancellationToken cancellationToken) =>
        SqlParameters.Prepare(_text.ToString()).Bind([.. _values]).Query(transaction, cancellationToken);

    /// <summary>Appends a list, structure or map, whose elements are bound one by one.</summary>
    /// <param name="items">Nested value.</param>
    /// <returns>The same statement.</returns>
    private BoundStatement AppendNested(IEnumerable items)
    {
        if (items is IEnumerable<KeyValuePair<string, object?>> fields)
        {
            _ = Append("{");
            var separator = string.Empty;
            foreach (var (name, value) in fields)
            {
                _ = Append(separator).Append($"'{name.Replace("'", "''", StringComparison.Ordinal)}': ").AppendValue(value);
                separator = ", ";
            }

            return Append("}");
        }

        if (items is IEnumerable<KeyValuePair<object, object?>> pairs)
        {
            _ = Append("MAP {");
            var separator = string.Empty;
            foreach (var (key, value) in pairs)
            {
                _ = Append(separator).AppendValue(key).Append(": ").AppendValue(value);
                separator = ", ";
            }

            return Append("}");
        }

        _ = Append("[");
        var comma = string.Empty;
        foreach (var item in items)
        {
            _ = Append(comma).AppendValue(item);
            comma = ", ";
        }

        return Append("]");
    }
}
