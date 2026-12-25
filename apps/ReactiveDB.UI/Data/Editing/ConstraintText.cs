// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>Messages for values that a table refuses, worded the same for every source.</summary>
internal static class ConstraintText
{
    /// <summary>Explains a repeated key or unique value.</summary>
    /// <param name="columns">Columns that must be unique together, or an empty list when the source did not name them.</param>
    /// <returns>The message and the column when there is only one.</returns>
    internal static (string Message, string? Column) Duplicate(IReadOnlyList<string> columns) => columns.Count switch
    {
        0 => ("Another row already has the same unique value.", null),
        1 => ($"Another row already has this value in '{columns[0]}'.", columns[0]),
        _ => ($"Another row already has the same combination of '{string.Join("' and '", columns)}'.", null),
    };

    /// <summary>Explains a missing value.</summary>
    /// <param name="column">Column.</param>
    /// <returns>The message and the column.</returns>
    internal static (string Message, string? Column) Required(string column) => ($"'{column}' needs a value.", column);

    /// <summary>Explains a value that the column cannot store.</summary>
    /// <param name="column">Column.</param>
    /// <param name="detail">Sentence of the source about the reason, or null.</param>
    /// <returns>The message and the column.</returns>
    internal static (string Message, string? Column) Invalid(string column, string? detail = null) =>
        ($"The value in '{column}' does not fit the type of the column.{(detail is null ? string.Empty : $" {detail}")}", column);

    /// <summary>Explains text that is too long.</summary>
    /// <param name="column">Column, or null when the source did not name it.</param>
    /// <returns>The message and the column.</returns>
    internal static (string Message, string? Column) TooLong(string? column) =>
        (column is null ? "A value is too long for its column." : $"The value in '{column}' is too long.", column);

    /// <summary>Explains a number or date outside the range of a column.</summary>
    /// <param name="column">Column, or null when the source did not name it.</param>
    /// <returns>The message and the column.</returns>
    internal static (string Message, string? Column) OutOfRange(string? column) =>
        (column is null ? "A number is too large or too small for its column." : $"The value in '{column}' is too large or too small.", column);

    /// <summary>Explains a violated row condition.</summary>
    /// <param name="table">Table.</param>
    /// <param name="name">Constraint name or expression, or null when the source did not name it.</param>
    /// <returns>The message with the condition when it is known, and its column when it uses only one.</returns>
    internal static (string Message, string? Column) Check(TableModel table, string? name)
    {
        var check = table.Checks is [var only] ? only : null;
        foreach (var candidate in table.Checks)
        {
            check = name is not null && (candidate.Name == name || candidate.Expression == name) ? candidate : check;
        }

        var rule = check?.Expression ?? name;
        return (rule is null ? "The row breaks a rule of this table." : $"The row breaks the rule {rule}.", check is null ? null : SingleColumn(table, check.Expression));
    }

    /// <summary>Explains a reference to a missing row.</summary>
    /// <param name="table">Table with the reference.</param>
    /// <param name="target">Referenced table.</param>
    /// <returns>The message and the column when the reference has only one.</returns>
    internal static (string Message, string? Column) MissingParent(TableModel table, string? target)
    {
        ForeignKeyModel? found = null;
        var count = 0;
        foreach (var key in table.ForeignKeys)
        {
            var matches = target is null || key.Target.Name == target;
            found = matches ? key : found;
            count += matches ? 1 : 0;
        }

        // With several references to the same table, the source does not say which one failed.
        var name = target ?? (count == 1 ? found!.Target.Name : null);
        return (
            name is null ? "The row refers to a row that does not exist." : $"There is no matching row in '{name}'.",
            count == 1 && found!.Columns is [var column] ? column : null);
    }

    /// <summary>Explains a row that other rows need.</summary>
    /// <param name="source">Table with the reference, or null when the source did not name it.</param>
    /// <returns>The message.</returns>
    internal static (string Message, string? Column) StillUsed(string? source) =>
        (source is null ? "Other rows still use this row." : $"Rows in '{source}' still use this row.", null);

    /// <summary>Finds the only column used by an expression.</summary>
    /// <param name="table">Table.</param>
    /// <param name="expression">SQL condition.</param>
    /// <returns>The column, or null when there are none or several.</returns>
    private static string? SingleColumn(TableModel table, string expression)
    {
        string? found = null;
        var tokens = new SqlTokens(expression);
        while (tokens.MoveNext())
        {
            var name = tokens.Kind is SqlTokenKind.Word or SqlTokenKind.Name ? tokens.Name : null;
            foreach (var column in table.Columns)
            {
                if (name is null || !name.Equals(column.Name, StringComparison.OrdinalIgnoreCase) || column.Name == found)
                {
                    continue;
                }

                if (found is not null)
                {
                    return null;
                }

                found = column.Name;
            }
        }

        return found;
    }
}
