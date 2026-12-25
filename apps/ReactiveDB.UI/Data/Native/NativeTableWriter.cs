// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Native;

/// <summary>Stores typed rows in one transaction.</summary>
internal sealed class NativeTableWriter
{
    /// <summary>Destination and treatment of existing rows.</summary>
    private readonly StoreRequest _request;

    /// <summary>Destination with its schema.</summary>
    private readonly string _table;

    /// <summary>Type group of every column.</summary>
    private readonly NativeType[] _types;

    /// <summary>Statements that insert the rows.</summary>
    private readonly NativeInsert _insert;

    /// <summary>Finds the number of a row in its file.</summary>
    private readonly Func<long, long> _numberOf;

    /// <summary>Rows waiting for the next statement.</summary>
    private readonly List<object?[]> _group = [];

    /// <summary>Source rows before the current group.</summary>
    private long _read;

    /// <summary>Initializes a new instance of the <see cref="NativeTableWriter"/> class.</summary>
    /// <param name="request">Destination and treatment of existing rows.</param>
    /// <param name="numberOf">Finds the number of a row in its file.</param>
    private NativeTableWriter(StoreRequest request, Func<long, long> numberOf)
    {
        _request = request;
        _numberOf = numberOf;
        _table = $"{request.Table.Schema ?? NativeScope.MainSchema}.{request.Table.Name}";
        _types = new NativeType[request.Columns.Count];
        for (var index = 0; index < _types.Length; index++)
        {
            _types[index] = NativeValue.Classify(request.Columns[index].Type);
        }

        _insert = new(_table, request, _types);
    }

    /// <summary>Stores every row, or nothing when a row fails.</summary>
    /// <param name="store">Destination database.</param>
    /// <param name="request">Destination and treatment of existing rows.</param>
    /// <param name="rows">Rows in the column order of the request.</param>
    /// <param name="progress">Receives the number of rows staged so far.</param>
    /// <param name="cancellationToken">Undoes the work.</param>
    /// <returns>The number of stored rows.</returns>
    internal static async ValueTask<long> StoreAsync(NativeStore store, StoreRequest request, RowShape rows, IProgress<long> progress, CancellationToken cancellationToken)
    {
        Check(request);
        store.CheckChangeable(request.Table.Name);
        long stored = 0;

        // The rows are read once, so a lost commit cannot be repeated.
        _ = await store.Writer.RunAsync(
            token => store.CommitAsync(
                async (transaction, staging) =>
                {
                    var writer = new NativeTableWriter(request, rows.NumberOf);
                    await writer.PrepareAsync(transaction, staging).ConfigureAwait(false);
                    stored = await writer.InsertAsync(transaction, rows, progress, staging).ConfigureAwait(false);
                },
                token),
            false,
            cancellationToken).ConfigureAwait(false);
        return stored;
    }

    /// <summary>Checks names and settings before anything is read.</summary>
    /// <param name="request">Destination and treatment of existing rows.</param>
    /// <exception cref="ArgumentException">A name cannot be used, or the key is missing.</exception>
    private static void Check(StoreRequest request)
    {
        if (request.Columns.Count == 0)
        {
            throw new ArgumentException("Choose at least one column.", nameof(request));
        }

        CheckName(request.Table.Name);
        foreach (var column in request.Columns)
        {
            CheckName(column.Name);
        }

        if (request.Conflict is not KeyConflict.Stop && request.Key.Count == 0)
        {
            throw new ArgumentException("Choose the key columns that identify an existing row.", nameof(request));
        }
    }

    /// <summary>Requires a name that ReactiveDB accepts without quotes, because it has no quoted names for tables and new columns.</summary>
    /// <param name="name">Table or column name.</param>
    /// <exception cref="ArgumentException">The name cannot be used.</exception>
    private static void CheckName(string name)
    {
        var isValid = name.Length != 0 && !char.IsAsciiDigit(name[0]);
        foreach (var character in name)
        {
            isValid &= char.IsLetterOrDigit(character) || character is '_';
        }

        if (!isValid)
        {
            throw new ArgumentException($"'{name}' is not a valid name. Use letters, digits and underscores, and do not start with a digit.", nameof(name));
        }
    }

    /// <summary>Writes one column of a new table.</summary>
    /// <param name="column">Column definition.</param>
    /// <returns>The declaration.</returns>
    private static string Declare(ColumnModel column)
    {
        var initial = string.IsNullOrWhiteSpace(column.Default) ? string.Empty : $" DEFAULT {column.Default}";
        return $"{column.Name} {column.Type}{initial}{(column.Required ? " NOT NULL" : string.Empty)}";
    }

    /// <summary>Creates or empties the destination.</summary>
    /// <param name="transaction">Open transaction.</param>
    /// <param name="cancellationToken">Undoes the work.</param>
    /// <returns>Completion of the change.</returns>
    private async ValueTask PrepareAsync(DatabaseTransaction transaction, CancellationToken cancellationToken)
    {
        if (_request.Mode is StoreMode.Append)
        {
            return;
        }

        if (_request.Mode is StoreMode.Replace)
        {
            _ = await transaction.ExecuteSqlAsync($"DELETE FROM {_table}", cancellationToken).ConfigureAwait(false);
            return;
        }

        var parts = new List<string>(_request.Columns.Count + 1);
        foreach (var column in _request.Columns)
        {
            parts.Add(Declare(column));
        }

        if (_request.Key.Count != 0)
        {
            parts.Add($"PRIMARY KEY ({string.Join(", ", _request.Key)})");
        }

        _ = await transaction.ExecuteSqlAsync($"CREATE TABLE {_table} ({string.Join(", ", parts)})", cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Inserts every row in groups.</summary>
    /// <param name="transaction">Open transaction.</param>
    /// <param name="rows">Source rows.</param>
    /// <param name="progress">Receives the number of rows staged so far.</param>
    /// <param name="cancellationToken">Undoes the work.</param>
    /// <returns>The number of stored rows.</returns>
    private async ValueTask<long> InsertAsync(DatabaseTransaction transaction, RowShape rows, IProgress<long> progress, CancellationToken cancellationToken)
    {
        long stored = 0;
        await foreach (var row in rows.Rows.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            _group.Add(Convert(row, _numberOf(_read + _group.Count + 1)));
            if (_group.Count != _insert.Capacity)
            {
                continue;
            }

            stored += await FlushAsync(transaction, cancellationToken).ConfigureAwait(false);
            progress.Report(_read);
        }

        if (_group.Count != 0)
        {
            stored += await FlushAsync(transaction, cancellationToken).ConfigureAwait(false);
            progress.Report(_read);
        }

        return stored;
    }

    /// <summary>Converts one row to the declared types.</summary>
    /// <param name="row">Source values.</param>
    /// <param name="number">One-based row number.</param>
    /// <returns>Values for the statement.</returns>
    /// <exception cref="FormatException">A value does not fit, or the row has too many values.</exception>
    private object?[] Convert(object?[] row, long number)
    {
        if (row.Length > _types.Length)
        {
            throw new FormatException($"Row {number:N0} has {StatusText.Count(row.Length, "value")}, but only {StatusText.Count(_types.Length, "column")} can receive them.");
        }

        var values = new object?[_types.Length];
        for (var column = 0; column < row.Length; column++)
        {
            var declared = _request.Columns[column];
            try
            {
                values[column] = NativeValue.Convert(row[column], _types[column], declared.Type);
            }
            catch (Exception error) when (error is FormatException or OverflowException or ArgumentException)
            {
                throw new FormatException($"Row {number:N0}, column '{declared.Name}': '{CellText.Preview(row[column])}' is not a valid {declared.Type} value.", error);
            }
        }

        return values;
    }

    /// <summary>Inserts the waiting rows.</summary>
    /// <param name="transaction">Open transaction.</param>
    /// <param name="cancellationToken">Undoes the work.</param>
    /// <returns>The number of stored rows.</returns>
    private async ValueTask<long> FlushAsync(DatabaseTransaction transaction, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        long stored;
        try
        {
            stored = await _insert.ExecuteAsync(transaction, _group, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error) when (error is FormatException or InvalidOperationException)
        {
            await ExplainAsync(transaction, cancellationToken).ConfigureAwait(false);
            throw;
        }

        _read += _group.Count;
        _group.Clear();
        return stored;
    }

    /// <summary>Repeats a failed group row by row to name the row at fault. The transaction is undone in any case.</summary>
    /// <param name="transaction">Failing transaction.</param>
    /// <param name="cancellationToken">Undoes the work.</param>
    /// <returns>Completion when no single row fails.</returns>
    private async ValueTask ExplainAsync(DatabaseTransaction transaction, CancellationToken cancellationToken)
    {
        for (var index = 0; index < _group.Count; index++)
        {
            try
            {
                _ = await _insert.ExecuteAsync(transaction, [_group[index]], cancellationToken).ConfigureAwait(false);
            }
            catch (Exception error) when (error is FormatException or InvalidOperationException)
            {
                throw Located(error, _numberOf(_read + index + 1));
            }
        }
    }

    /// <summary>Adds the row number and advice to a database error.</summary>
    /// <param name="error">Database error.</param>
    /// <param name="number">One-based row number.</param>
    /// <returns>The complete error.</returns>
    private Exception Located(Exception error, long number)
    {
        if (error.Message.StartsWith("The conflict target", StringComparison.Ordinal))
        {
            var key = string.Join(", ", _request.Key);
            return new InvalidOperationException(
                $"'{_request.Table.Name}' has no primary key or unique constraint on ({key}), so existing rows cannot be recognized. Add one first, or choose other key columns.",
                error);
        }

        var message = $"Row {number:N0}: {error.Message}";
        return error is FormatException ? new FormatException(message, error) : new InvalidOperationException(message, error);
    }
}
