// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>Writes the statements that read and change rows of one table of a relational source.</summary>
internal sealed class ServerStatements
{
    /// <summary>Rows in one statement.</summary>
    internal const int GroupSize = 200;

    /// <summary>Text between column names.</summary>
    private const string Comma = ", ";

    /// <summary>Relational adapter.</summary>
    private readonly ProviderDialect _provider;

    /// <summary>Writes names.</summary>
    private readonly ISqlDialect _dialect;

    /// <summary>Table being changed.</summary>
    private readonly TableModel _table;

    /// <summary>Positions of the key columns.</summary>
    private readonly int[] _key;

    /// <summary>Table name.</summary>
    private readonly string _name;

    /// <summary>Initializes a new instance of the <see cref="ServerStatements"/> class.</summary>
    /// <param name="provider">Relational adapter.</param>
    /// <param name="dialect">Writes names.</param>
    /// <param name="plan">Changes of the table.</param>
    internal ServerStatements(ProviderDialect provider, ISqlDialect dialect, ChangePlan plan)
    {
        _provider = provider;
        _dialect = dialect;
        _table = plan.Table;
        _key = plan.Key;
        _name = dialect.Relation(plan.Table.Item);
    }

    /// <summary>Gets a value indicating whether an INSERT returns the stored key itself.</summary>
    internal bool ReturnsKey => !IsMySql && !(IsSqlServer && _table.Triggers.Count != 0);

    /// <summary>Gets the query for the key that MySQL assigned to the last new row.</summary>
    internal ServerStatement AssignedKey => new(_provider, "SELECT LAST_INSERT_ID()");

    /// <summary>Gets a value indicating whether the source is MySQL or MariaDB.</summary>
    private bool IsMySql => ReferenceEquals(_provider, ProviderDialect.MySql);

    /// <summary>Gets a value indicating whether the source is SQL Server.</summary>
    private bool IsSqlServer => ReferenceEquals(_provider, ProviderDialect.SqlServer);

    /// <summary>Gets a value indicating whether the source is SQLite.</summary>
    private bool IsSqlite => ReferenceEquals(_provider, ProviderDialect.Sqlite);

    /// <summary>Writes the default of a column for an UPDATE.</summary>
    /// <param name="column">Column.</param>
    /// <param name="provider">Relational adapter, or null for ReactiveDB.</param>
    /// <returns>The keyword, or the default expression for SQLite, which lacks the keyword.</returns>
    internal static string Default(ColumnModel column, ProviderDialect? provider)
    {
        if (!ReferenceEquals(provider, ProviderDialect.Sqlite))
        {
            return "DEFAULT";
        }

        return column.Default is null ? "NULL" : $"({column.Default})";
    }

    /// <summary>Reads rows and keeps other writers away from them until the transaction ends.</summary>
    /// <param name="keys">Keys, at most <see cref="GroupSize"/>.</param>
    /// <returns>The query, which returns every column of the table.</returns>
    internal ServerStatement Lock(RowKey[] keys)
    {
        var columns = string.Join(Comma, Array.ConvertAll([.. _table.Columns], _dialect.Shown));
        var hint = IsSqlServer ? " WITH (UPDLOCK, HOLDLOCK)" : string.Empty;

        // A SQLite transaction locks the whole file when it starts.
        return AppendWhere(new(_provider, $"SELECT {columns} FROM {_name}{hint}"), keys).Append(IsSqlServer || IsSqlite ? string.Empty : " FOR UPDATE");
    }

    /// <summary>Removes rows.</summary>
    /// <param name="keys">Keys, at most <see cref="GroupSize"/>.</param>
    /// <returns>The statement.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal ServerStatement Delete(params RowKey[] keys) => AppendWhere(new(_provider, $"DELETE FROM {_name}"), keys);

    /// <summary>Changes the given columns of one row and leaves the others alone.</summary>
    /// <param name="key">Key of the row.</param>
    /// <param name="values">Positions and values.</param>
    /// <returns>The statement.</returns>
    internal ServerStatement Update(RowKey key, (int Column, object? Value)[] values)
    {
        var statement = new ServerStatement(_provider, $"UPDATE {_name} SET ");
        var separator = string.Empty;
        foreach (var (column, value) in values)
        {
            var model = _table.Columns[column];
            statement = statement.Append($"{separator}{_dialect.Declared(model.Name)} = ");
            statement = value is DefaultValue ? statement.Append(Default(model, _provider)) : statement.AppendValue(value, model);
            separator = Comma;
        }

        return AppendWhere(statement, [key]);
    }

    /// <summary>Adds one row. Columns with their default are left out.</summary>
    /// <param name="change">New row.</param>
    /// <returns>The statement, which returns the key when <see cref="ReturnsKey"/> is set.</returns>
    internal ServerStatement Insert(PlannedChange change)
    {
        var values = Array.FindAll(change.Values, static value => value.Value is not DefaultValue);
        var keys = Array.ConvertAll(_key, column => _dialect.Column(_table.Columns[column].Name));
        var output = ReturnsKey && IsSqlServer ? $" OUTPUT {string.Join(Comma, Array.ConvertAll(keys, static key => $"inserted.{key}"))}" : string.Empty;
        var hasIdentity = IsSqlServer && Array.Exists(values, value => _table.Columns[value.Column].IsIdentity);
        var statement = new ServerStatement(_provider, hasIdentity ? $"SET IDENTITY_INSERT {_name} ON; INSERT INTO {_name}" : $"INSERT INTO {_name}");
        statement = values.Length == 0
            ? statement.Append(IsMySql ? " () VALUES ()" : $"{output} DEFAULT VALUES")
            : AppendRow(statement, values, output);
        if (ReturnsKey && !IsSqlServer)
        {
            return statement.Append($" RETURNING {string.Join(Comma, keys)}");
        }

        return hasIdentity ? statement.Append($"; SET IDENTITY_INSERT {_name} OFF") : statement;
    }

    /// <summary>Lists the changed columns that could hold NULL for a moment while rows exchange unique values.</summary>
    /// <param name="change">Update.</param>
    /// <returns>Positions with a missing value.</returns>
    internal (int Column, object? Value)[] Vacate(PlannedChange change)
    {
        // A row of PostgreSQL without a key moves when it changes, so it can change only once.
        var isFixed = IsSqlite || !RowIdentity.IsHidden(_table.Columns[_key[0]]);
        var values = Array.FindAll(change.Values, value => isFixed && value.Value is not null && CanVacate(_table.Columns[value.Column]));
        return Array.ConvertAll(values, static value => (value.Column, (object?)null));
    }

    /// <summary>Finds a name.</summary>
    /// <param name="names">Names.</param>
    /// <param name="name">Name to find.</param>
    /// <returns>Whether the list has the name.</returns>
    private static bool Contains(IReadOnlyList<string> names, string name)
    {
        foreach (var candidate in names)
        {
            if (candidate == name)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Appends column names and values of a new row.</summary>
    /// <param name="statement">Statement.</param>
    /// <param name="values">Positions and values.</param>
    /// <param name="output">SQL between the names and the values.</param>
    /// <returns>The same statement.</returns>
    private ServerStatement AppendRow(ServerStatement statement, (int Column, object? Value)[] values, string output)
    {
        var names = Array.ConvertAll(values, value => _dialect.Declared(_table.Columns[value.Column].Name));
        statement = statement.Append($" ({string.Join(Comma, names)}){output} VALUES (");
        var separator = string.Empty;
        foreach (var (column, value) in values)
        {
            statement = statement.Append(separator).AppendValue(value, _table.Columns[column]);
            separator = Comma;
        }

        return statement.Append(")");
    }

    /// <summary>Appends the condition that finds rows by key.</summary>
    /// <param name="statement">Statement.</param>
    /// <param name="keys">Keys.</param>
    /// <returns>The same statement.</returns>
    private ServerStatement AppendWhere(ServerStatement statement, RowKey[] keys)
    {
        statement = statement.Append(" WHERE ");
        if (_key.Length == 1 && keys.Length > 1 && !Array.Exists(keys, static key => key.Values[0] is null))
        {
            var column = _table.Columns[_key[0]];
            statement = statement.Append($"{_dialect.Column(column.Name)} IN (");
            for (var index = 0; index < keys.Length; index++)
            {
                statement = statement.Append(index == 0 ? string.Empty : Comma).AppendValue(keys[index].Values[0], column);
            }

            return statement.Append(")");
        }

        for (var index = 0; index < keys.Length; index++)
        {
            statement = AppendKey(statement.Append(index == 0 ? "(" : " OR ("), keys[index]).Append(")");
        }

        return statement;
    }

    /// <summary>Appends the comparison of every key column.</summary>
    /// <param name="statement">Statement.</param>
    /// <param name="key">Key.</param>
    /// <returns>The same statement.</returns>
    private ServerStatement AppendKey(ServerStatement statement, RowKey key)
    {
        for (var index = 0; index < _key.Length; index++)
        {
            var column = _table.Columns[_key[index]];
            var value = key.Values[index];
            statement = statement.Append(index == 0 ? string.Empty : " AND ").Append(_dialect.Column(column.Name));

            // SQLite allows a missing value in a key.
            statement = value is null ? statement.Append(" IS NULL") : statement.Append(" = ").AppendValue(value, column);
        }

        return statement;
    }

    /// <summary>Reports whether a unique column can be empty for a moment.</summary>
    /// <param name="column">Column.</param>
    /// <returns>Whether a unique key or index uses the optional column.</returns>
    private bool CanVacate(ColumnModel column)
    {
        if (column.Required)
        {
            return false;
        }

        foreach (var key in _table.Keys)
        {
            if (!key.IsPrimary && Contains(key.Columns, column.Name))
            {
                return true;
            }
        }

        foreach (var index in _table.Indexes)
        {
            if (index.IsUnique && Contains(index.Parts, column.Name))
            {
                return true;
            }
        }

        return false;
    }
}
