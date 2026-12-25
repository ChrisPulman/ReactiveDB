// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Guides;

/// <summary>The columns that a question can use, with the names shown to the user.</summary>
/// <param name="source">Source.</param>
/// <param name="question">Question.</param>
/// <param name="tables">Definitions by the names within the question.</param>
internal sealed class QuestionColumns(GuideSource source, Question question, IReadOnlyDictionary<string, TableModel> tables)
{
    /// <summary>Reports whether values can be added.</summary>
    /// <param name="kind">Kind of values.</param>
    /// <returns>Whether they are numbers.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool IsNumber(ValueKind kind) => kind is ValueKind.Integer or ValueKind.Number or ValueKind.Real;

    /// <summary>Reports whether values are dates, with or without a time.</summary>
    /// <param name="kind">Kind of values.</param>
    /// <returns>Whether they can be grouped by periods.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool IsDate(ValueKind kind) => kind is ValueKind.Date or ValueKind.Timestamp or ValueKind.Instant;

    /// <summary>Lists every column of the tables.</summary>
    /// <returns>Columns with their definitions.</returns>
    internal List<(QuestionColumn Column, ColumnModel Model)> All()
    {
        var result = new List<(QuestionColumn Column, ColumnModel Model)>();
        foreach (var table in question.Tables)
        {
            foreach (var column in tables[table.Alias].Columns)
            {
                result.Add((new(table.Alias, column.Name), column));
            }
        }

        return result;
    }

    /// <summary>Lists every column of the tables as columns of the answer.</summary>
    /// <returns>Columns. The name of a table precedes a name that an earlier table has too.</returns>
    internal List<QuestionField> Fields()
    {
        var fields = new List<QuestionField>();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (column, _) in All())
        {
            fields.Add(new(used.Add(column.Name) ? column.Name : $"{column.Table} {column.Name}") { Column = column });
        }

        return fields;
    }

    /// <summary>Names a column, with its table when the question has several.</summary>
    /// <param name="column">Column.</param>
    /// <returns>Display text.</returns>
    internal string Name(QuestionColumn column) => question.Tables.Count == 1 ? column.Name : $"{column.Table}.{column.Name}";

    /// <summary>Finds the table of a column.</summary>
    /// <param name="column">Column.</param>
    /// <returns>The definition.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal TableModel Table(QuestionColumn column) => tables[column.Table];

    /// <summary>Reports whether the values of a column can be added up. A calculated column of a view can have no known type.</summary>
    /// <param name="column">Column.</param>
    /// <returns>Whether the column holds numbers, or can hold them.</returns>
    internal bool CanAdd(QuestionColumn column) => tables.GetValueOrDefault(column.Table)?.Column(column.Name) is { } model && (model.Type.Length == 0 || IsNumber(Kind(model)));

    /// <summary>Finds how the values of a column are typed.</summary>
    /// <param name="column">Column, or null.</param>
    /// <returns>The kind, which is text for an unknown column.</returns>
    internal ValueKind Kind(QuestionColumn? column) => column is not null && tables.GetValueOrDefault(column.Table)?.Column(column.Name) is { } model
        ? Kind(model)
        : ValueKind.Text;

    /// <summary>Finds how the values of a column are typed.</summary>
    /// <param name="column">Definition.</param>
    /// <returns>The kind.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal ValueKind Kind(ColumnModel column) => source.Format(column).Kind;
}
