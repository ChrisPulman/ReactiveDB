// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>Turns errors of the ReactiveDB engine into messages for the person who edits.</summary>
internal static class NativeErrors
{
    /// <summary>Quotes names in engine messages.</summary>
    private const char Quote = '\'';

    /// <summary>Explains a rejected change.</summary>
    /// <param name="error">Engine error.</param>
    /// <param name="table">Table being changed.</param>
    /// <param name="index">Position of the change.</param>
    /// <returns>The exception with the column when the engine names it.</returns>
    internal static RowChangeException Explain(Exception error, TableModel table, int index)
    {
        var (message, column) = Describe(error.Message, table);
        return new(message, error) { Index = index, Column = column };
    }

    /// <summary>Reports whether an error describes the data instead of a lost connection, a cancellation or a conflict with another writer.</summary>
    /// <param name="error">Engine error.</param>
    /// <returns>Whether changing the row can solve the error.</returns>
    internal static bool IsRejection(Exception error) =>
        error is InvalidOperationException or FormatException or ArgumentException or OverflowException or NotSupportedException or InvalidCastException
        && !error.Message.StartsWith("Transaction conflict", StringComparison.Ordinal);

    /// <summary>Recognizes the messages of the engine.</summary>
    /// <param name="message">Engine message.</param>
    /// <param name="table">Table being changed.</param>
    /// <returns>A plain message and the rejected column.</returns>
    private static (string Message, string? Column) Describe(string message, TableModel table)
    {
        if (message.Contains("duplicate primary key", StringComparison.OrdinalIgnoreCase))
        {
            return ConstraintText.Duplicate(table.RowKey);
        }

        if (message.StartsWith("Duplicate value for UNIQUE (", StringComparison.Ordinal))
        {
            var start = message.IndexOf('(', StringComparison.Ordinal) + 1;
            return ConstraintText.Duplicate(message[start..message.LastIndexOf(')')].Split(", "));
        }

        if (message.Contains("CHECK constraint", StringComparison.Ordinal))
        {
            return ConstraintText.Check(table, null);
        }

        return message.EndsWith("cannot be null.", StringComparison.Ordinal) ? ConstraintText.Required(Name(message, 0)) : DescribeReference(message, table);
    }

    /// <summary>Recognizes messages about references between tables and about single values.</summary>
    /// <param name="message">Engine message.</param>
    /// <param name="table">Table being changed.</param>
    /// <returns>A plain message and the rejected column.</returns>
    private static (string Message, string? Column) DescribeReference(string message, TableModel table)
    {
        if (message.StartsWith("Foreign key in ", StringComparison.Ordinal))
        {
            return ConstraintText.MissingParent(table, Name(message, 1));
        }

        if (message.Contains("still references", StringComparison.Ordinal))
        {
            return ConstraintText.StillUsed(Name(message, 0));
        }

        return message.StartsWith("Invalid value for column", StringComparison.Ordinal) ? ConstraintText.Invalid(Name(message, 0)) : (message, null);
    }

    /// <summary>Extracts a quoted name.</summary>
    /// <param name="message">Engine message.</param>
    /// <param name="number">Zero-based position among the quoted names.</param>
    /// <returns>The name, or an empty string.</returns>
    private static string Name(string message, int number)
    {
        // Names are every second part, because a quote starts and another one ends each of them.
        var parts = message.Split(Quote);
        var index = number + number + 1;
        return index < parts.Length ? parts[index] : string.Empty;
    }
}
