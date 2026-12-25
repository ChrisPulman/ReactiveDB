// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>Finds the values that a column accepts, so that they can be chosen from a list.</summary>
internal static class ValueChoices
{
    /// <summary>Characters that do not change the meaning of a condition with a single column.</summary>
    private const string Ignored = "()[],\"`";

    /// <summary>Characters after which a number can start.</summary>
    private const string BeforeNumber = "([,=";

    /// <summary>Words for true and false.</summary>
    private static readonly string[] Flags = ["true", "false"];

    /// <summary>Lists the values of a column.</summary>
    /// <param name="table">Table.</param>
    /// <param name="column">Column position.</param>
    /// <param name="format">Column rules.</param>
    /// <returns>Texts to choose from, or an empty list when any value is possible.</returns>
    internal static IReadOnlyList<string> For(TableModel table, int column, ColumnFormat format)
    {
        if (format.Kind is ValueKind.Boolean)
        {
            return Flags;
        }

        if (format.Choices.Count != 0)
        {
            return format.Choices;
        }

        foreach (var check in table.Checks)
        {
            var (shape, values) = Split(check.Expression);
            if (values.Count != 0 && IsList(shape, table.Columns[column].Name.Replace(" ", string.Empty, StringComparison.Ordinal), values.Count))
            {
                return values;
            }
        }

        return [];
    }

    /// <summary>Recognizes the forms of a list of values. PostgreSQL stores an array, and SQL Server stores one comparison for each value.</summary>
    /// <param name="shape">Condition without its values.</param>
    /// <param name="name">Column name without spaces.</param>
    /// <param name="count">Number of values.</param>
    /// <returns>Whether the condition compares only this column and allows only these values.</returns>
    private static bool IsList(string shape, string name, int count)
    {
        var comparisons = new string[count];
        Array.Fill(comparisons, $"{name}=");
        return shape.Equals($"{name}IN", StringComparison.OrdinalIgnoreCase)
            || shape.Equals($"{name}=ANYARRAY", StringComparison.OrdinalIgnoreCase)
            || shape.Equals(string.Join("OR", comparisons), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Separates the values of a condition from its other characters.</summary>
    /// <param name="expression">Condition.</param>
    /// <returns>The condition without values, spaces, quotes, casts, commas and parentheses, and the values.</returns>
    private static (string Shape, List<string> Values) Split(string expression)
    {
        var shape = new StringBuilder(expression.Length);
        var values = new List<string>();
        var previous = '(';
        var index = 0;
        while (index < expression.Length)
        {
            var symbol = expression[index];
            if (symbol == '\'')
            {
                index = ReadText(expression, index + 1, values);
            }
            else if (BeforeNumber.Contains(previous, StringComparison.Ordinal) && (char.IsAsciiDigit(symbol) || symbol == '-'))
            {
                var end = Skip(expression, index + 1, static value => char.IsAsciiDigit(value) || value == '.');
                values.Add(expression[index..end]);
                index = end;
            }
            else if (symbol == ':')
            {
                // A cast such as "::character varying" ends before the next separator.
                index = Skip(expression, index, static value => !",)]=".Contains(value, StringComparison.Ordinal));
            }
            else
            {
                _ = char.IsWhiteSpace(symbol) || Ignored.Contains(symbol, StringComparison.Ordinal) ? shape : shape.Append(symbol);
                index++;
            }

            previous = char.IsWhiteSpace(symbol) ? previous : symbol;
        }

        return (shape.ToString(), values);
    }

    /// <summary>Reads a text literal.</summary>
    /// <param name="expression">Condition.</param>
    /// <param name="start">First character after the quote.</param>
    /// <param name="values">Receives the text.</param>
    /// <returns>The position after the literal.</returns>
    private static int ReadText(string expression, int start, List<string> values)
    {
        var text = new StringBuilder();
        var index = start;
        while (index < expression.Length)
        {
            if (expression[index] == '\'')
            {
                index++;
                if (index == expression.Length || expression[index] != '\'')
                {
                    break;
                }
            }

            _ = text.Append(expression[index]);
            index++;
        }

        values.Add(text.ToString());
        return index;
    }

    /// <summary>Finds the end of characters of a kind.</summary>
    /// <param name="expression">Condition.</param>
    /// <param name="start">First position.</param>
    /// <param name="belongs">Recognizes a character.</param>
    /// <returns>The position after them.</returns>
    private static int Skip(string expression, int start, Func<char, bool> belongs)
    {
        var end = start;
        while (end < expression.Length && belongs(expression[end]))
        {
            end++;
        }

        return end;
    }
}
