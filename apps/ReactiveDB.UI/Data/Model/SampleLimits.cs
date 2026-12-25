// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Model;

/// <summary>Values that the conditions of a table allow in a column.</summary>
/// <param name="First">Smallest number, or null.</param>
/// <param name="Last">Largest number, or null.</param>
/// <param name="Choices">Allowed values, or null.</param>
internal sealed record SampleLimits(decimal? First, decimal? Last, IReadOnlyList<string>? Choices)
{
    /// <summary>Type of MySQL that lists its values.</summary>
    private const string EnumType = "enum";

    /// <summary>Words of a comparison before its value.</summary>
    private const int ValuePlace = 2;

    /// <summary>Comparisons with a number that SQL Server puts in parentheses.</summary>
    private static readonly string[] Comparisons = [">", "<", "=", ">=", "<="];

    /// <summary>Reads simple conditions such as price &gt;= 0 or status IN ('new', 'paid').</summary>
    /// <param name="table">Table.</param>
    /// <param name="column">Column.</param>
    /// <returns>The limits. Conditions that are not simple are ignored.</returns>
    internal static SampleLimits Read(TableModel table, ColumnModel column)
    {
        var limits = new SampleLimits(null, null, column.Type.StartsWith(EnumType, StringComparison.OrdinalIgnoreCase) ? Constants(column.Type, 0) : null);
        foreach (var check in table.Checks)
        {
            var expression = PortableSql.Convert(check.Expression, static name => name) ?? check.Expression;
            limits = limits.Add(expression, column.Name);
        }

        return limits;
    }

    /// <summary>Reads the constants after a position.</summary>
    /// <param name="sql">Expression.</param>
    /// <param name="start">Position before the opening parenthesis.</param>
    /// <returns>Constants up to the closing parenthesis.</returns>
    internal static List<string> Constants(string sql, int start)
    {
        var values = new List<string>();
        var tokens = new SqlTokens(sql.AsSpan(start));
        while (tokens.MoveNext() && !tokens.Is(")"))
        {
            if (tokens.Kind is SqlTokenKind.Text)
            {
                values.Add(tokens.Current.ToString().Trim('\'').Replace("''", "'", StringComparison.Ordinal));
            }
            else if (decimal.TryParse(tokens.Current, NumberStyles.Number, CultureInfo.InvariantCulture, out _))
            {
                values.Add(tokens.Current.ToString());
            }
        }

        return values;
    }

    /// <summary>Selects the narrower of two limits.</summary>
    /// <param name="known">Present limit, or null.</param>
    /// <param name="found">Limit of another condition, or null.</param>
    /// <param name="select">Selects one of two limits.</param>
    /// <returns>The limit, or null when there is none.</returns>
    private static decimal? Narrow(decimal? known, decimal? found, Func<decimal, decimal, decimal> select) => known is { } left && found is { } right ? select(left, right) : known ?? found;

    /// <summary>Reads a number of a condition.</summary>
    /// <param name="words">Words of the condition.</param>
    /// <param name="index">Position of the number.</param>
    /// <returns>The number, or null when there is another word.</returns>
    private static decimal? Number(List<(string Text, int End)> words, int index) =>
        index < words.Count && decimal.TryParse(words[index].Text, NumberStyles.Number, CultureInfo.InvariantCulture, out var number) ? number : null;

    /// <summary>Splits a condition into its words.</summary>
    /// <param name="sql">Condition.</param>
    /// <returns>The words with the positions of their ends.</returns>
    private static List<(string Text, int End)> Split(string sql)
    {
        var words = new List<(string Text, int End)>();
        var tokens = new SqlTokens(sql);
        while (tokens.MoveNext())
        {
            // Operators with two characters are two symbols without a space between them.
            var word = tokens.Kind is SqlTokenKind.Name ? tokens.Name : tokens.Current.ToString();
            if (word is "=" && words is [.., ("<" or ">", var end)] && end == tokens.Start)
            {
                words[^1] = ($"{words[^1].Text}=", tokens.End);
                continue;
            }

            // SQL Server stores every number of a condition in parentheses.
            if (word is ")" && words is [.., var (comparison, _), ("(", _), _] && Array.IndexOf(Comparisons, comparison) >= 0)
            {
                words.RemoveAt(words.Count - ValuePlace);
                continue;
            }

            words.Add((word, tokens.End));
        }

        return words;
    }

    /// <summary>Reads a condition such as status = 'new' OR status = 'paid', the form in which SQL Server stores IN.</summary>
    /// <param name="words">Words of the condition.</param>
    /// <param name="column">Column name.</param>
    /// <returns>The values, or null when the condition says something else.</returns>
    private static List<string>? Alternatives(List<(string Text, int End)> words, string column)
    {
        const int comparison = ValuePlace + 1;
        const int step = comparison + 1;
        if (words.Count % step != comparison)
        {
            return null;
        }

        var values = new List<string>();
        for (var index = 0; index < words.Count; index += step)
        {
            var isLast = index + comparison == words.Count;
            if (words[index + 1].Text is not "="
                || !words[index].Text.Equals(column, StringComparison.OrdinalIgnoreCase)
                || (!isLast && !words[index + comparison].Text.Equals("OR", StringComparison.OrdinalIgnoreCase)))
            {
                return null;
            }

            values.AddRange(Constants(words[index + ValuePlace].Text, 0));
        }

        return values.Count == (words.Count + 1) / step ? values : null;
    }

    /// <summary>Adds the limits of a condition.</summary>
    /// <param name="sql">Condition.</param>
    /// <param name="column">Column name.</param>
    /// <returns>The combined limits.</returns>
    private SampleLimits Add(string sql, string column)
    {
        var limits = this;
        var words = Split(sql);
        if (words.Exists(static word => word.Text.Equals("OR", StringComparison.OrdinalIgnoreCase)))
        {
            return Alternatives(words, column) is { } values ? limits with { Choices = values } : limits;
        }

        for (var index = 0; index + ValuePlace < words.Count; index++)
        {
            if (words[index].Text.Equals(column, StringComparison.OrdinalIgnoreCase))
            {
                limits = limits.Add(sql, words, index + 1);
            }
        }

        return limits;
    }

    /// <summary>Adds the limit of a comparison.</summary>
    /// <param name="sql">Condition.</param>
    /// <param name="words">Words of the condition.</param>
    /// <param name="index">Position of the comparison.</param>
    /// <returns>The combined limits.</returns>
    private SampleLimits Add(string sql, List<(string Text, int End)> words, int index)
    {
        const int betweenWords = 3;
        var comparison = words[index].Text.ToUpperInvariant();
        if (comparison is "IN")
        {
            return Constants(sql, words[index].End) is { Count: > 0 } choices ? this with { Choices = choices } : this;
        }

        return Number(words, index + 1) is { } number ? Add(comparison, number, Number(words, index + betweenWords)) : this;
    }

    /// <summary>Adds the limit of a comparison with a number.</summary>
    /// <param name="comparison">Operator in capital letters.</param>
    /// <param name="number">Number after the operator.</param>
    /// <param name="last">Second number of BETWEEN, or null.</param>
    /// <returns>The combined limits.</returns>
    private SampleLimits Add(string comparison, decimal number, decimal? last) => comparison switch
    {
        "BETWEEN" => this with { First = Narrow(First, number, Math.Max), Last = Narrow(Last, last, Math.Min) },
        ">" => this with { First = Narrow(First, number + 1, Math.Max) },
        ">=" => this with { First = Narrow(First, number, Math.Max) },
        "<" => this with { Last = Narrow(Last, number - 1, Math.Min) },
        "<=" => this with { Last = Narrow(Last, number, Math.Min) },
        _ => this,
    };
}
