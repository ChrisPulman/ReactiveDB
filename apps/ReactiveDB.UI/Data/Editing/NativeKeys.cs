// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>Writes conditions that find rows by their keys. The form decides whether the engine seeks or reads the whole table.</summary>
/// <param name="dialect">Writes names and literals.</param>
/// <param name="table">Table.</param>
/// <param name="ordinals">Positions of the key columns.</param>
internal sealed class NativeKeys(ISqlDialect dialect, TableModel table, int[] ordinals)
{
    /// <summary>Keys in one statement.</summary>
    internal const int GroupSize = 1000;

    /// <summary>Gets the key columns.</summary>
    internal ColumnModel[] Columns { get; } = Array.ConvertAll(ordinals, ordinal => table.Columns[ordinal]);

    /// <summary>Appends a condition for a query, which seeks a single key when it can be written as a literal.</summary>
    /// <param name="statement">Statement that ends before the condition.</param>
    /// <param name="keys">Keys.</param>
    /// <returns>The same statement.</returns>
    internal BoundStatement AppendSeek(BoundStatement statement, IReadOnlyList<RowKey> keys)
    {
        if (Columns.Length != 1 || !AreLiterals(keys))
        {
            return AppendMatch(statement, keys);
        }

        _ = statement.Append($" WHERE {dialect.Column(Columns[0].Name)} IN (");
        for (var index = 0; index < keys.Count; index++)
        {
            _ = statement.Append(index == 0 ? string.Empty : ", ").Append(dialect.Literal(keys[index].Values[0], Columns[0].Type));
        }

        return statement.Append(")");
    }

    /// <summary>Appends a condition for a change, where comparing with a list of literals is much slower.</summary>
    /// <param name="statement">Statement that ends before the condition.</param>
    /// <param name="keys">Keys.</param>
    /// <returns>The same statement.</returns>
    internal BoundStatement AppendMatch(BoundStatement statement, IReadOnlyList<RowKey> keys)
    {
        var aliases = new string[Columns.Length];
        for (var index = 0; index < aliases.Length; index++)
        {
            aliases[index] = string.Create(CultureInfo.InvariantCulture, $"k{index}");
        }

        var names = string.Join(", ", aliases);
        _ = Columns.Length == 1
            ? statement.Append($" WHERE {dialect.Column(Columns[0].Name)} IN (SELECT k0 FROM (VALUES ")
            : statement.Append(" WHERE row(").AppendList(Columns, dialect.Column).Append($") IN (SELECT row({names}) FROM (VALUES ");
        var rows = new object?[keys.Count][];
        for (var index = 0; index < rows.Length; index++)
        {
            rows[index] = keys[index].Values;
        }

        return statement.AppendRows(rows).Append($") AS s({names}))");
    }

    /// <summary>Reports whether every key has a type whose literal the engine seeks.</summary>
    /// <param name="keys">Keys with one value.</param>
    /// <returns>Whether literals can be used.</returns>
    private static bool AreLiterals(IReadOnlyList<RowKey> keys)
    {
        foreach (var key in keys)
        {
            if (key.Values[0] is not { } value || !(value is string or decimal || Convert.GetTypeCode(value) is >= TypeCode.SByte and <= TypeCode.UInt64))
            {
                return false;
            }
        }

        return true;
    }
}
