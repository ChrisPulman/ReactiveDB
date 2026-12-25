// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Checks and writes the parts and conditions of indexes for the ReactiveDB engine.</summary>
internal static class NativeIndex
{
    /// <summary>Prefix of the functions that treat text as SQLite does.</summary>
    internal const string SqlitePrefix = "SQLITE_";

    /// <summary>Functions of text that an index can hold, each also with the prefix of SQLite.</summary>
    private static readonly string[] Functions = ["LOWER", "UPPER", "TRIM", "LTRIM", "RTRIM"];

    /// <summary>Writes the parts and the condition of an index as the catalog of the engine returns them. What the engine does not know stays as it is.</summary>
    /// <param name="table">Table with the columns.</param>
    /// <param name="index">Index in any spelling.</param>
    /// <returns>The index in the spelling of the engine.</returns>
    internal static IndexModel Standard(TableModel table, IndexModel index) => index with
    {
        Parts = SqlList.Map(index.Parts, part => Part(table.Columns, part)),
        Filter = Condition(table.Columns, index.Filter),
    };

    /// <summary>Writes a condition as the catalog of the engine returns it, with the names of the columns as the table spells them.</summary>
    /// <param name="columns">Columns of the table.</param>
    /// <param name="filter">Condition, or null.</param>
    /// <returns>The condition, or null.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string? Condition(IReadOnlyList<ColumnModel> columns, string? filter) =>
        IndexCondition.Parse(filter) is { } condition ? condition.Write(Find(columns, condition.Column)?.Name ?? condition.Column) : filter;

    /// <summary>Writes the parts and the condition of an index.</summary>
    /// <param name="table">Table with the columns.</param>
    /// <param name="index">Index.</param>
    /// <returns>The end of the statement that creates it.</returns>
    /// <exception cref="ArgumentException">The engine does not accept the index.</exception>
    internal static string Write(TableModel table, IndexModel index)
    {
        Check(table, index);
        var stored = Standard(table, index);
        var condition = string.IsNullOrWhiteSpace(stored.Filter) ? string.Empty : $" WHERE {stored.Filter}";
        return $"({string.Join(SqlList.Comma, stored.Parts)}){condition}";
    }

    /// <summary>Rejects an index that the engine does not accept.</summary>
    /// <param name="table">Table with the columns.</param>
    /// <param name="index">Index.</param>
    /// <exception cref="ArgumentException">A part or the condition is not possible.</exception>
    internal static void Check(TableModel table, IndexModel index)
    {
        if ((PartsProblem(table, index.Parts) ?? FilterProblem(table, index.Filter)) is { } problem)
        {
            throw new ArgumentException($"Index {index.Name}: {problem}");
        }
    }

    /// <summary>Reports whether an index can hold a function of text.</summary>
    /// <param name="name">Function name in capitals.</param>
    /// <returns>Whether it is one of the usual functions.</returns>
    internal static bool IsFunction(string name) => Array.IndexOf(Functions, name) >= 0;

    /// <summary>Explains why the engine rejects the parts of an index.</summary>
    /// <param name="table">Table with the columns.</param>
    /// <param name="parts">Columns and functions of columns.</param>
    /// <returns>What to change, or null when the engine accepts all of them.</returns>
    internal static string? PartsProblem(TableModel table, IReadOnlyList<string> parts)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in parts)
        {
            var function = Find(table.Columns, part) is null ? IndexFunction.Parse(part) : null;
            if (function is null ? !IsName(part) : !IsKnown(function.Name))
            {
                return $"{part} cannot be part of an index here. Use columns, or lower, upper, trim, ltrim or rtrim of a text column, without a direction.";
            }

            var name = function?.Column ?? part;
            if (Find(table.Columns, name) is not { } column)
            {
                return Missing(name);
            }

            if (TypeProblem(column, function) is { } problem)
            {
                return problem;
            }

            if (!used.Add(Part(table.Columns, part)))
            {
                return $"{part} is listed twice.";
            }
        }

        return null;
    }

    /// <summary>Explains why the engine rejects the condition of an index.</summary>
    /// <param name="table">Table with the columns.</param>
    /// <param name="filter">Condition, or null.</param>
    /// <returns>What to change, or null when the engine accepts it.</returns>
    internal static string? FilterProblem(TableModel table, string? filter)
    {
        if (string.IsNullOrWhiteSpace(filter))
        {
            return null;
        }

        if (IndexCondition.Parse(filter) is not { } condition)
        {
            return "The condition can only be one column that IS NULL, that IS NOT NULL, or that equals a whole number, such as closed IS NULL or state = 1.";
        }

        if (Find(table.Columns, condition.Column) is not { } column)
        {
            return Missing(condition.Column);
        }

        return condition.Number is { } number ? NumberProblem(column, number) : null;
    }

    /// <summary>Explains why the engine cannot index the values of a column.</summary>
    /// <param name="column">Column.</param>
    /// <param name="function">Function that the index applies to it, or null.</param>
    /// <returns>What to change, or null.</returns>
    private static string? TypeProblem(ColumnModel column, IndexFunction? function)
    {
        var type = NativeTypes.TryParse(column.Type);
        if (function is not null && type?.Name is not NativeTypes.Text)
        {
            return $"{column.Name} holds no text, so {function.Name} cannot be used with it.";
        }

        return type is not null && NativeTypes.IsNested(type) ? $"{column.Name} holds lists or structures, which cannot be indexed." : null;
    }

    /// <summary>Explains why the engine cannot compare a column with a number in a condition.</summary>
    /// <param name="column">Column.</param>
    /// <param name="number">Number.</param>
    /// <returns>What to change, or null.</returns>
    private static string? NumberProblem(ColumnModel column, long number) => NativeTypes.TryParse(column.Type)?.Name switch
    {
        "BIGINT" => null,
        "INTEGER" => number is >= int.MinValue and <= int.MaxValue ? null : string.Create(CultureInfo.InvariantCulture, $"{number} does not fit into {column.Name}, which is INTEGER."),
        _ => $"{column.Name} is {column.Type}. Only a column of the type INTEGER or BIGINT can be compared with a number here.",
    };

    /// <summary>Explains that a column does not exist.</summary>
    /// <param name="name">Name.</param>
    /// <returns>The sentence.</returns>
    private static string Missing(string name) => $"This table has no column {name}.";

    /// <summary>Writes a part of an index as the catalog of the engine returns it.</summary>
    /// <param name="columns">Columns of the table.</param>
    /// <param name="part">Part in any spelling.</param>
    /// <returns>The part.</returns>
    private static string Part(IReadOnlyList<ColumnModel> columns, string part)
    {
        if (Find(columns, part) is { } column)
        {
            return column.Name;
        }

        return IndexFunction.Parse(part) is { } function && IsKnown(function.Name) ? function.Write(Find(columns, function.Column)?.Name ?? function.Column) : part;
    }

    /// <summary>Finds a column without regard to case.</summary>
    /// <param name="columns">Columns of the table.</param>
    /// <param name="name">Name, or another part of an index.</param>
    /// <returns>The column, or null.</returns>
    private static ColumnModel? Find(IReadOnlyList<ColumnModel> columns, string name)
    {
        foreach (var column in columns)
        {
            if (column.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return column;
            }
        }

        return null;
    }

    /// <summary>Reports whether a part is only a name.</summary>
    /// <param name="part">Part.</param>
    /// <returns>Whether it can be the name of a column.</returns>
    private static bool IsName(string part) => StoredToken.Read(part) is [{ IsName: true }];

    /// <summary>Reports whether the engine accepts a function in an index.</summary>
    /// <param name="name">Function name in capitals.</param>
    /// <returns>Whether it is a function of text, with or without the prefix of SQLite.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool IsKnown(string name) => IsFunction(name.StartsWith(SqlitePrefix, StringComparison.Ordinal) ? name[SqlitePrefix.Length..] : name);
}
