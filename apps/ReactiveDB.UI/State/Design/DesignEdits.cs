// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>Changes of a table definition that keep keys, references, checks and indexes in step with the columns.</summary>
internal static class DesignEdits
{
    /// <summary>Start of a default that takes the next number of a sequence.</summary>
    internal const string NextValue = "nextval(";

    /// <summary>Replaces one item of a list.</summary>
    /// <typeparam name="T">Item type.</typeparam>
    /// <param name="items">Items.</param>
    /// <param name="index">Position of the replaced item, or a larger number to add one.</param>
    /// <param name="item">New item, or null to remove the current one.</param>
    /// <returns>The new list.</returns>
    internal static IReadOnlyList<T> With<T>(IReadOnlyList<T> items, int index, T? item)
        where T : class
    {
        var result = new List<T>(items);
        if (index < result.Count)
        {
            result.RemoveAt(index);
        }

        if (item is not null)
        {
            result.Insert(Math.Min(index, result.Count), item);
        }

        return result;
    }

    /// <summary>
    /// Renames a column everywhere in the table. A new column also gets the type that suits its name, until another one is chosen or it gets automatic numbers.
    /// A column without a name keeps a blank one of its own, so that keys and indexes still know it when the name is typed.
    /// A name that two columns have by mistake stays with the other one, which keeps its keys and indexes.
    /// </summary>
    /// <param name="table">Table.</param>
    /// <param name="index">Column position.</param>
    /// <param name="name">New name.</param>
    /// <param name="dialect">Rules of the source.</param>
    /// <returns>The changed table.</returns>
    internal static TableModel Rename(TableModel table, int index, string name, ISqlDialect dialect)
    {
        var column = table.Columns[index];
        var isBlank = string.IsNullOrWhiteSpace(name);
        if (name == column.Name || (isBlank && string.IsNullOrWhiteSpace(column.Name)))
        {
            return table;
        }

        name = isBlank ? FreeBlank(table) : name;
        var isSuggested = column is { Original: null, IsIdentity: false } && column.Type == TypeSuggestion.For(column.Name, dialect.Types);
        var renamed = Set(table, index, column with { Name = name, Type = isSuggested ? TypeSuggestion.For(name, dialect.Types) : column.Type });
        if (IsShared(table, column.Name))
        {
            return renamed;
        }

        var names = new Dictionary<string, string>(StringComparer.Ordinal) { [column.Name] = name };
        var rename = new SqlRename(names, text => SqlName.IsSimple(text) ? text : dialect.Column(text));

        // The parts of an index lose their outer spaces, so a blank name is quoted there.
        var quoted = SqlName.Quote(name, '"', '"');
        var parts = isBlank ? new SqlRename(new Dictionary<string, string>(StringComparer.Ordinal) { [column.Name] = quoted }, _ => quoted) : rename;
        return renamed with
        {
            Columns = SqlList.Map(renamed.Columns, other => other.Computed is null ? other : other with { Computed = rename.Text(other.Computed) }),
            Keys = SqlList.Map(table.Keys, key => key with { Columns = rename.Names(key.Columns) }),
            ForeignKeys = SqlList.Map(table.ForeignKeys, key => key with
            {
                Columns = rename.Names(key.Columns),
                TargetColumns = IsSame(key.Target, table) ? rename.Names(key.TargetColumns) : key.TargetColumns,
            }),
            Checks = SqlList.Map(table.Checks, check => check with { Expression = rename.Text(check.Expression) }),
            Indexes = SqlList.Map(table.Indexes, entry => entry with { Parts = SqlList.Map(entry.Parts, parts.Part), Filter = rename.Optional(entry.Filter) }),
        };
    }

    /// <summary>Replaces a column.</summary>
    /// <param name="table">Table.</param>
    /// <param name="index">Column position.</param>
    /// <param name="column">New definition.</param>
    /// <returns>The changed table.</returns>
    internal static TableModel Set(TableModel table, int index, ColumnModel column) =>
        table.Columns[index] == column ? table : table with { Columns = With(table.Columns, index, column) };

    /// <summary>Adds a column without a name.</summary>
    /// <param name="table">Table.</param>
    /// <param name="index">Position.</param>
    /// <param name="types">Types of the source, most common first.</param>
    /// <returns>The changed table.</returns>
    internal static TableModel AddColumn(TableModel table, int index, IReadOnlyList<string> types)
    {
        var columns = new List<ColumnModel>(table.Columns);
        columns.Insert(index, new(FreeBlank(table), TypeSuggestion.For(string.Empty, types)));
        return table with { Columns = columns };
    }

    /// <summary>Removes a column with every key, reference, check and index that needs it. Another column with the same name keeps them.</summary>
    /// <param name="table">Table.</param>
    /// <param name="index">Column position.</param>
    /// <returns>The changed table.</returns>
    internal static TableModel RemoveColumn(TableModel table, int index)
    {
        var name = table.Columns[index].Name;
        var remaining = table with { Columns = With(table.Columns, index, null) };
        return IsShared(table, name) ? remaining : remaining with
        {
            Keys = Without(table.Keys, key => SqlList.Contains(key.Columns, name)),
            ForeignKeys = Without(table.ForeignKeys, key => SqlList.Contains(key.Columns, name) || (IsSame(key.Target, table) && SqlList.Contains(key.TargetColumns, name))),
            Checks = Without(table.Checks, check => SqlExpression.Mentions(check.Expression, name)),
            Indexes = Without(table.Indexes, entry => Array.Exists([.. entry.Parts, entry.Filter ?? string.Empty], part => part == name || SqlExpression.Mentions(part, name))),
        };
    }

    /// <summary>Moves a column.</summary>
    /// <param name="table">Table.</param>
    /// <param name="index">Column position.</param>
    /// <param name="offset">Places to move, negative for up.</param>
    /// <returns>The changed table, or the same one when the column is already at the end.</returns>
    internal static TableModel Move(TableModel table, int index, int offset)
    {
        var target = index + offset;
        if (target < 0 || target >= table.Columns.Count)
        {
            return table;
        }

        var columns = new List<ColumnModel>(table.Columns);
        columns.RemoveAt(index);
        columns.Insert(target, table.Columns[index]);
        return table with { Columns = columns };
    }

    /// <summary>Adds a column to the primary key or removes it. Every column of the key needs a value.</summary>
    /// <param name="table">Table.</param>
    /// <param name="index">Column position.</param>
    /// <param name="belongs">Whether the column belongs to the key.</param>
    /// <param name="dialect">Rules of the source, or null when only new columns change.</param>
    /// <returns>The changed table.</returns>
    internal static TableModel SetPrimary(TableModel table, int index, bool belongs, ISqlDialect? dialect)
    {
        var column = table.Columns[index];
        var position = IndexOf(table.Keys, static key => key.IsPrimary);
        if (IsPrimary(table, column.Name) == belongs)
        {
            return table;
        }

        if (belongs)
        {
            var key = position < 0 ? new(null, true, []) : table.Keys[position];
            var keys = With(table.Keys, position < 0 ? table.Keys.Count : position, key with { Columns = [.. key.Columns, column.Name] });
            return Set(table, index, column with { Required = true }) with { Keys = keys };
        }

        var rest = Without(table.Keys[position].Columns, name => name == column.Name);
        var changed = table with { Keys = With(table.Keys, position, rest.Count == 0 ? null : table.Keys[position] with { Columns = rest }) };
        return column.IsIdentity && !IsNumberingFixed(column, dialect) ? Set(changed, index, column with { IsIdentity = false }) : changed;
    }

    /// <summary>Removes a key. The columns of a primary key also stop their automatic numbers, because most sources number only keys.</summary>
    /// <param name="table">Table.</param>
    /// <param name="index">Key position.</param>
    /// <param name="dialect">Rules of the source.</param>
    /// <returns>The changed table.</returns>
    internal static TableModel RemoveKey(TableModel table, int index, ISqlDialect dialect)
    {
        var key = table.Keys[index];
        var columns = key.IsPrimary
            ? SqlList.Map(table.Columns, column => SqlList.Contains(key.Columns, column.Name) && !IsNumberingFixed(column, dialect) ? column with { IsIdentity = false } : column)
            : table.Columns;
        return table with { Columns = columns, Keys = With(table.Keys, index, null) };
    }

    /// <summary>Adds or removes a unique key on one column.</summary>
    /// <param name="table">Table.</param>
    /// <param name="index">Column position.</param>
    /// <param name="isUnique">Whether each value may occur only once.</param>
    /// <returns>The changed table.</returns>
    internal static TableModel SetUnique(TableModel table, int index, bool isUnique)
    {
        var name = table.Columns[index].Name;
        if (IsUnique(table, name) == isUnique)
        {
            return table;
        }

        return isUnique
            ? table with { Keys = [.. table.Keys, new(null, false, [name])] }
            : table with
            {
                Keys = Without(table.Keys, key => !key.IsPrimary && key.Columns is [var only] && only == name),
                Indexes = Without(table.Indexes, entry => entry is { IsUnique: true, Filter: null, Parts: [var only] } && only == name),
            };
    }

    /// <summary>Changes the type of a column. Automatic numbers stop when the new type has no numbers.</summary>
    /// <param name="table">Table.</param>
    /// <param name="index">Column position.</param>
    /// <param name="type">Type, which can be incomplete while it is typed.</param>
    /// <returns>The changed table.</returns>
    internal static TableModel SetType(TableModel table, int index, string type)
    {
        var column = table.Columns[index];
        return Set(table, index, column with { Type = type, IsIdentity = column.IsIdentity && CanNumber(type) });
    }

    /// <summary>Reports whether a type can hold automatic numbers. Unknown types are left to the source.</summary>
    /// <param name="type">Type.</param>
    /// <returns>Whether it can.</returns>
    internal static bool CanNumber(string type) => TypeMeaning.Shape(type).Family is TypeFamily.Integer or TypeFamily.Decimal or TypeFamily.Other;

    /// <summary>Starts or stops automatic numbers in a column.</summary>
    /// <param name="table">Table.</param>
    /// <param name="index">Column position.</param>
    /// <param name="isNumbered">Whether new rows get the next number.</param>
    /// <returns>The changed table.</returns>
    internal static TableModel SetNumbered(TableModel table, int index, bool isNumbered)
    {
        var column = table.Columns[index];
        return IsNumbered(column) == isNumbered ? table : Set(table, index, column with { IsIdentity = isNumbered, Default = null });
    }

    /// <summary>Reports whether a column belongs to the primary key.</summary>
    /// <param name="table">Table.</param>
    /// <param name="column">Column name.</param>
    /// <returns>Whether it does.</returns>
    internal static bool IsPrimary(TableModel table, string column) => IndexOf(table.Keys, key => key.IsPrimary && SqlList.Contains(key.Columns, column)) >= 0;

    /// <summary>Reports whether a column alone has a unique key or index.</summary>
    /// <param name="table">Table.</param>
    /// <param name="column">Column name.</param>
    /// <returns>Whether it does.</returns>
    internal static bool IsUnique(TableModel table, string column) =>
        IndexOf(table.Keys, key => !key.IsPrimary && key.Columns is [var only] && only == column) >= 0
        || IndexOf(table.Indexes, entry => entry is { IsUnique: true, Filter: null, Parts: [var only] } && only == column) >= 0;

    /// <summary>Reports whether new rows get the next number in a column.</summary>
    /// <param name="column">Column.</param>
    /// <returns>Whether they do.</returns>
    internal static bool IsNumbered(ColumnModel column) => column.IsIdentity || column.Default?.TrimStart().StartsWith(NextValue, StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>Reports whether a stored column has to keep its way of numbering rows.</summary>
    /// <param name="column">Column.</param>
    /// <param name="dialect">Rules of the source, or null when only new columns change.</param>
    /// <returns>Whether numbering can neither start nor stop.</returns>
    internal static bool IsNumberingFixed(ColumnModel column, ISqlDialect? dialect) =>
        dialect is not null && column.Original is not null && (dialect.Features & (DialectFeatures.Identity | DialectFeatures.IdentityChanges)) == DialectFeatures.Identity;

    /// <summary>Reports whether a person chooses the type of a column.</summary>
    /// <param name="column">Column.</param>
    /// <param name="dialect">Rules of the source.</param>
    /// <returns>False when the type follows from the formula of the column.</returns>
    internal static bool HasType(ColumnModel column, ISqlDialect dialect) => column.Computed is null || (dialect.Features & DialectFeatures.ComputedTypes) != 0;

    /// <summary>Removes new columns that never got a name.</summary>
    /// <param name="table">Table.</param>
    /// <returns>The table without them, or the same one.</returns>
    internal static TableModel WithoutBlanks(TableModel table)
    {
        var result = table;
        for (var index = table.Columns.Count - 1; index >= 0; index--)
        {
            if (table.Columns[index].Original is null && string.IsNullOrWhiteSpace(table.Columns[index].Name))
            {
                // The rest of the primary key stays.
                result = RemoveColumn(SetPrimary(result, index, false, null), index);
            }
        }

        return result;
    }

    /// <summary>Reports whether a reference points to its own table.</summary>
    /// <param name="target">Referenced table.</param>
    /// <param name="table">Table.</param>
    /// <returns>Whether both are the same.</returns>
    internal static bool IsSame(CatalogItem target, TableModel table) => target.Name == table.Item.Name && target.Schema == table.Item.Schema;

    /// <summary>Finds an item.</summary>
    /// <typeparam name="T">Item type.</typeparam>
    /// <param name="items">Items.</param>
    /// <param name="matches">Condition.</param>
    /// <returns>Its position, or -1.</returns>
    internal static int IndexOf<T>(IReadOnlyList<T> items, Predicate<T> matches)
    {
        for (var index = 0; index < items.Count; index++)
        {
            if (matches(items[index]))
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>Removes items.</summary>
    /// <typeparam name="T">Item type.</typeparam>
    /// <param name="items">Items.</param>
    /// <param name="matches">Whether an item is removed.</param>
    /// <returns>The remaining items.</returns>
    internal static List<T> Without<T>(IReadOnlyList<T> items, Predicate<T> matches)
    {
        var result = new List<T>(items);
        _ = result.RemoveAll(matches);
        return result;
    }

    /// <summary>Reports whether two columns have the same name by mistake.</summary>
    /// <param name="table">Table.</param>
    /// <param name="name">Name of a column.</param>
    /// <returns>Whether another column has it too.</returns>
    private static bool IsShared(TableModel table, string name)
    {
        var count = 0;
        foreach (var column in table.Columns)
        {
            count += column.Name == name ? 1 : 0;
        }

        return count > 1;
    }

    /// <summary>Finds a blank name that no other column has.</summary>
    /// <param name="table">Table.</param>
    /// <returns>The name.</returns>
    private static string FreeBlank(TableModel table)
    {
        var length = 1;
        while (table.Column(new(' ', length)) is not null)
        {
            length++;
        }

        return new(' ', length);
    }
}
