// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.UI.Data.Native;

/// <summary>Writes and runs the INSERT statements of one table. Statements for equal numbers of rows are prepared once.</summary>
internal sealed class NativeInsert
{
    /// <summary>Largest number of rows in one statement.</summary>
    private const int MaximumRows = 200;

    /// <summary>Largest number of values in one statement.</summary>
    private const int MaximumValues = 4000;

    /// <summary>Type group of every column.</summary>
    private readonly NativeType[] _types;

    /// <summary>Text before the inserted values.</summary>
    private readonly string _start;

    /// <summary>Text after the inserted values.</summary>
    private readonly string _end;

    /// <summary>Number of values in a row that are parameters.</summary>
    private readonly int _parameters;

    /// <summary>Statement for a complete group, or null until it is needed.</summary>
    private SqlParameterTemplate? _template;

    /// <summary>Initializes a new instance of the <see cref="NativeInsert"/> class.</summary>
    /// <param name="table">Table with its schema.</param>
    /// <param name="request">Destination and treatment of existing rows.</param>
    /// <param name="types">Type group of every column.</param>
    internal NativeInsert(string table, StoreRequest request, NativeType[] types)
    {
        _types = types;
        var names = new string[types.Length];
        for (var index = 0; index < names.Length; index++)
        {
            names[index] = request.Columns[index].Name;
            _parameters += types[index] is NativeType.Nested ? 0 : 1;
        }

        _start = $"INSERT INTO {table} ({string.Join(", ", names)}) VALUES ";
        _end = Conflict(names, request);
        Capacity = Math.Clamp(MaximumValues / types.Length, 1, MaximumRows);
    }

    /// <summary>Gets the number of rows that one statement should insert.</summary>
    internal int Capacity { get; }

    /// <summary>Runs one INSERT.</summary>
    /// <param name="transaction">Open transaction.</param>
    /// <param name="rows">Converted rows.</param>
    /// <param name="cancellationToken">Stops the statement.</param>
    /// <returns>The number of stored rows.</returns>
    internal ValueTask<long> ExecuteAsync(DatabaseTransaction transaction, List<object?[]> rows, CancellationToken cancellationToken)
    {
        if (_parameters == 0)
        {
            return transaction.ExecuteSqlAsync(Write(rows), cancellationToken);
        }

        var values = new object?[rows.Count * _parameters];
        var next = 0;
        foreach (var row in rows)
        {
            for (var column = 0; column < row.Length; column++)
            {
                if (_types[column] is NativeType.Nested)
                {
                    continue;
                }

                values[next] = row[column];
                next++;
            }
        }

        return Template(rows).Bind(values).ExecuteAsync(transaction, cancellationToken);
    }

    /// <summary>Writes the clause for rows whose key exists.</summary>
    /// <param name="names">Column names.</param>
    /// <param name="request">Key and treatment of existing rows.</param>
    /// <returns>The clause, or empty text to stop at such a row.</returns>
    private static string Conflict(string[] names, StoreRequest request)
    {
        if (request.Conflict is KeyConflict.Stop)
        {
            return string.Empty;
        }

        var key = NativeWords.Set(request.Key);
        var changes = new List<string>(names.Length);
        foreach (var name in names)
        {
            if (!key.Contains(name))
            {
                changes.Add($"{name} = excluded.{name}");
            }
        }

        var action = request.Conflict is KeyConflict.Skip || changes.Count == 0 ? "NOTHING" : $"UPDATE SET {string.Join(", ", changes)}";
        return $" ON CONFLICT ({string.Join(", ", request.Key)}) DO {action}";
    }

    /// <summary>Gets the prepared statement for a number of rows.</summary>
    /// <param name="rows">Converted rows.</param>
    /// <returns>The statement.</returns>
    private SqlParameterTemplate Template(List<object?[]> rows)
    {
        // The text differs for every group when it contains values.
        if (rows.Count != Capacity || _parameters != _types.Length)
        {
            return SqlParameters.Prepare(Write(rows));
        }

        _template ??= SqlParameters.Prepare(Write(rows));
        return _template;
    }

    /// <summary>Writes an INSERT. Lists, structures and maps cannot be parameters, so their values are part of the text.</summary>
    /// <param name="rows">Converted rows.</param>
    /// <returns>The statement.</returns>
    private string Write(List<object?[]> rows)
    {
        var text = new StringBuilder(_start);
        for (var index = 0; index < rows.Count; index++)
        {
            _ = text.Append(index == 0 ? "(" : ",(");
            WriteRow(text, rows[index]);
            _ = text.Append(')');
        }

        return text.Append(_end).ToString();
    }

    /// <summary>Writes the parameters and values of one row.</summary>
    /// <param name="text">Destination.</param>
    /// <param name="row">Converted row.</param>
    private void WriteRow(StringBuilder text, object?[] row)
    {
        for (var column = 0; column < row.Length; column++)
        {
            if (column != 0)
            {
                _ = text.Append(',');
            }

            if (_types[column] is NativeType.Nested)
            {
                NativeLiteral.Append(text, row[column]);
                continue;
            }

            // Bytes cannot be parameters, so the statement decodes their hexadecimal text.
            _ = text.Append(_types[column] is NativeType.Binary ? "unhex(?)" : "?");
        }
    }
}
