// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>Edits definitions the way a designer does.</summary>
internal static class DialectEdit
{
    /// <summary>Prepares a stored definition for editing.</summary>
    /// <param name="table">Stored definition.</param>
    /// <returns>The definition with stored names.</returns>
    internal static TableModel Start(TableModel table) =>
        table with { Columns = SqlList.Map(table.Columns, static column => column with { Original = column.Name }) };

    /// <summary>Adds a column at the end.</summary>
    /// <param name="table">Definition.</param>
    /// <param name="column">Column.</param>
    /// <returns>The changed definition.</returns>
    internal static TableModel Add(TableModel table, ColumnModel column) => table with { Columns = [.. table.Columns, column] };

    /// <summary>Adds a column after the first one.</summary>
    /// <param name="table">Definition.</param>
    /// <param name="column">Column.</param>
    /// <returns>The changed definition.</returns>
    internal static TableModel Insert(TableModel table, ColumnModel column)
    {
        var columns = new List<ColumnModel>(table.Columns);
        columns.Insert(1, column);
        return table with { Columns = columns };
    }

    /// <summary>Moves the first columns to the end.</summary>
    /// <param name="table">Definition.</param>
    /// <param name="count">Columns to move.</param>
    /// <returns>The changed definition.</returns>
    internal static TableModel Rotate(TableModel table, int count)
    {
        var columns = new List<ColumnModel>(table.Columns);
        var moved = columns.GetRange(0, count);
        columns.RemoveRange(0, count);
        columns.AddRange(moved);
        return table with { Columns = columns };
    }

    /// <summary>Removes a column.</summary>
    /// <param name="table">Definition.</param>
    /// <param name="name">Column name.</param>
    /// <returns>The changed definition.</returns>
    internal static TableModel Drop(TableModel table, string name)
    {
        var columns = new List<ColumnModel>(table.Columns);
        _ = columns.RemoveAll(column => column.Name == name);
        return table with { Columns = columns };
    }

    /// <summary>Changes one column.</summary>
    /// <param name="table">Definition.</param>
    /// <param name="name">Column name.</param>
    /// <param name="change">Change.</param>
    /// <returns>The changed definition.</returns>
    internal static TableModel Edit(TableModel table, string name, Func<ColumnModel, ColumnModel> change) =>
        table with { Columns = SqlList.Map(table.Columns, column => column.Name == name ? change(column) : column) };

    /// <summary>Renames a column in the whole definition.</summary>
    /// <param name="table">Definition.</param>
    /// <param name="name">Column name.</param>
    /// <param name="next">New name.</param>
    /// <returns>The changed definition.</returns>
    internal static TableModel Rename(TableModel table, string name, string next)
    {
        var rename = new SqlRename(new Dictionary<string, string> { [name] = next }, static column => column);
        return Edit(table, name, column => column with { Name = next }) with
        {
            Keys = SqlList.Map(table.Keys, key => key with { Columns = rename.Names(key.Columns) }),
            ForeignKeys = SqlList.Map(table.ForeignKeys, key => key with { Columns = rename.Names(key.Columns) }),
            Checks = SqlList.Map(table.Checks, check => check with { Expression = rename.Text(check.Expression) }),
            Indexes = SqlList.Map(table.Indexes, index => index with { Parts = SqlList.Map(index.Parts, rename.Part) }),
        };
    }

    /// <summary>Changes the type of a column.</summary>
    /// <param name="table">Definition.</param>
    /// <param name="name">Column name.</param>
    /// <param name="type">New type.</param>
    /// <returns>The changed definition.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static TableModel Retype(TableModel table, string name, string type) => Edit(table, name, column => column with { Type = type });

    /// <summary>Changes the default of a column.</summary>
    /// <param name="table">Definition.</param>
    /// <param name="name">Column name.</param>
    /// <param name="value">New default, or null.</param>
    /// <returns>The changed definition.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static TableModel Default(TableModel table, string name, string? value) => Edit(table, name, column => column with { Default = value });

    /// <summary>Changes whether a column accepts missing values.</summary>
    /// <param name="table">Definition.</param>
    /// <param name="name">Column name.</param>
    /// <param name="isRequired">Whether missing values are rejected.</param>
    /// <returns>The changed definition.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static TableModel Require(TableModel table, string name, bool isRequired) => Edit(table, name, column => column with { Required = isRequired });
}
