// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Admin;

/// <summary>One row of an administration list.</summary>
/// <param name="Table">List that contains the row.</param>
/// <param name="Values">Original values in column order.</param>
internal sealed record AdminRow(AdminTable Table, object?[] Values)
{
    /// <summary>Gets an original value.</summary>
    /// <param name="title">Column title.</param>
    /// <returns>The value, or null when the value or the column is missing.</returns>
    internal object? this[string title] => Table.Position(title) is >= 0 and var index && index < Values.Length ? Values[index] : null;

    /// <summary>Gets a value as text.</summary>
    /// <param name="title">Column title.</param>
    /// <returns>The complete text, or an empty string.</returns>
    internal string Text(string title) => this[title] is { } value ? CellText.Format(value) : string.Empty;

    /// <summary>Gets a whole number.</summary>
    /// <param name="title">Column title.</param>
    /// <returns>The number, or null.</returns>
    internal long? Whole(string title) => AdminText.Number(this[title]) is { } number ? (long)number : null;

    /// <summary>Gets a yes or no answer.</summary>
    /// <param name="title">Column title.</param>
    /// <returns>Whether the answer is yes.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal bool Flag(string title) => AdminText.IsTrue(this[title]);

    /// <summary>Gets the text that needs more room than a grid has, such as a statement.</summary>
    /// <returns>The complete text, or an empty string.</returns>
    internal string Detail()
    {
        foreach (var title in AdminNames.Details)
        {
            if (Text(title) is { Length: > 0 } text)
            {
                return text;
            }
        }

        return string.Empty;
    }

    /// <summary>Writes every value with its title.</summary>
    /// <returns>One line for each value that is not missing.</returns>
    internal string Describe()
    {
        var lines = new List<string>(Values.Length);
        for (var index = 0; index < Math.Min(Values.Length, Table.Columns.Count); index++)
        {
            var column = Table.Columns[index];
            if (AdminText.Format(Values[index], column.Format) is { Length: > 0 } text)
            {
                lines.Add($"{column.Title}: {text}");
            }
        }

        return string.Join(Environment.NewLine, lines);
    }
}
