// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Globalization;
using System.Text;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Hub;

/// <summary>
/// Finds conditions that the source of a table can check, so that it returns fewer rows. The engine checks every condition again,
/// so a condition is only used when the source keeps at least the rows that the engine would keep.
/// </summary>
internal static class HubFilters
{
    /// <summary>Sign of a negative number.</summary>
    private const string Minus = "-";

    /// <summary>Word of a condition with two limits.</summary>
    private const string Between = "BETWEEN";

    /// <summary>Word between two conditions, and between two limits.</summary>
    private const string And = "AND";

    /// <summary>Type of a time with a time zone.</summary>
    private const string InstantType = "TIMESTAMPTZ";

    /// <summary>Formats of dates in conditions.</summary>
    private static readonly string[] DateFormats = ["yyyy-MM-dd", "yyyy-MM-dd HH:mm", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-ddTHH:mm:ss"];

    /// <summary>Formats of times with an explicit time zone in conditions.</summary>
    private static readonly string[] InstantFormats =
        ["yyyy-MM-dd HH:mm:sszz", "yyyy-MM-dd HH:mm:sszzz", "yyyy-MM-dd HH:mm:ssZ", "yyyy-MM-ddTHH:mm:sszzz", "yyyy-MM-ddTHH:mm:ssZ"];

    /// <summary>Comparisons by their symbols.</summary>
    private static readonly FrozenDictionary<string, FilterOperator> Operators = new Dictionary<string, FilterOperator>
    {
        ["="] = FilterOperator.Equal,
        ["=="] = FilterOperator.Equal,
        ["<>"] = FilterOperator.NotEqual,
        ["!="] = FilterOperator.NotEqual,
        ["<"] = FilterOperator.Less,
        ["<="] = FilterOperator.LessOrEqual,
        [">"] = FilterOperator.Greater,
        [">="] = FilterOperator.GreaterOrEqual,
    }.ToFrozenDictionary();

    /// <summary>Finds the conditions on one table that apply to every returned row.</summary>
    /// <param name="tokens">Statement.</param>
    /// <param name="use">Place that reads the table.</param>
    /// <returns>Conditions on columns of the source.</returns>
    internal static IReadOnlyList<ColumnFilter> Find(IReadOnlyList<StoredToken> tokens, HubUse use)
    {
        var filters = new List<ColumnFilter>();
        var scope = use.Scope;
        if (scope.ConditionStart < 0)
        {
            return filters;
        }

        var start = scope.ConditionStart;
        var isRange = false;
        for (var index = start; index < scope.ConditionEnd; index++)
        {
            var token = tokens[index];
            if (token.Is("OR") || token.Is("CASE"))
            {
                // Parts of an alternative do not apply to every row.
                return [];
            }

            if (token.IsSymbol(StoredToken.Open))
            {
                index = StoredToken.Closing(tokens, index);
            }
            else if (token.Is(Between))
            {
                isRange = true;
            }
            else if (token.Is(And) && !isRange)
            {
                Add(filters, tokens, start, index, use);
                start = index + 1;
            }
            else if (token.Is(And))
            {
                isRange = false;
            }
        }

        Add(filters, tokens, start, scope.ConditionEnd, use);
        return filters;
    }

    /// <summary>Adds a condition when the source can check it.</summary>
    /// <param name="filters">Receives the condition.</param>
    /// <param name="tokens">Statement.</param>
    /// <param name="start">First token of the condition.</param>
    /// <param name="end">Token after the condition.</param>
    /// <param name="use">Place that reads the table.</param>
    private static void Add(List<ColumnFilter> filters, IReadOnlyList<StoredToken> tokens, int start, int end, HubUse use)
    {
        if (Column(tokens, ref start, end, use) is not { } column)
        {
            return;
        }

        if (start < end && tokens[start].Is(Between))
        {
            AddRange(filters, tokens, start + 1, end, column, use.Table);
            return;
        }

        var symbols = new StringBuilder();
        while (start < end && tokens[start].Kind is StoredTokenKind.Symbol && !tokens[start].IsSymbol(Minus))
        {
            _ = symbols.Append(tokens[start].Text);
            start++;
        }

        if (Operators.TryGetValue(symbols.ToString(), out var comparison) && Limit(tokens, start, end, column, comparison, use.Table) is { } filter)
        {
            filters.Add(filter);
        }
    }

    /// <summary>Adds the two limits of a range when the source can check them.</summary>
    /// <param name="filters">Receives the conditions.</param>
    /// <param name="tokens">Statement.</param>
    /// <param name="start">Token after BETWEEN.</param>
    /// <param name="end">Token after the condition.</param>
    /// <param name="column">Column.</param>
    /// <param name="table">Table.</param>
    private static void AddRange(List<ColumnFilter> filters, IReadOnlyList<StoredToken> tokens, int start, int end, HubColumn column, HubTable table)
    {
        var middle = start;
        while (middle < end && !tokens[middle].Is(And))
        {
            middle++;
        }

        // The limits of a symmetric range can be in either order. The word SYMMETRIC keeps its first limit from being a single literal.
        if (Limit(tokens, start, middle, column, FilterOperator.GreaterOrEqual, table) is not { } lower)
        {
            return;
        }

        filters.Add(lower);
        if (Limit(tokens, middle + 1, end, column, FilterOperator.LessOrEqual, table) is { } upper)
        {
            filters.Add(upper);
        }
    }

    /// <summary>Compares a column with the only literal in a range of tokens.</summary>
    /// <param name="tokens">Statement.</param>
    /// <param name="start">First token of the literal.</param>
    /// <param name="end">Token after the literal.</param>
    /// <param name="column">Column.</param>
    /// <param name="comparison">Comparison.</param>
    /// <param name="table">Table.</param>
    /// <returns>The condition, or null when the source cannot check it.</returns>
    private static ColumnFilter? Limit(IReadOnlyList<StoredToken> tokens, int start, int end, HubColumn column, FilterOperator comparison, HubTable table) =>
        Value(tokens, start, end, column.Family) is { } text && Convert(text, column, comparison, table) is { } value ? new(column.Origin, comparison, [value]) : null;

    /// <summary>Reads the column at the start of a condition.</summary>
    /// <param name="tokens">Statement.</param>
    /// <param name="position">First token of the condition. It receives the token after the column.</param>
    /// <param name="end">Token after the condition.</param>
    /// <param name="use">Place that reads the table.</param>
    /// <returns>The column, or null when the condition starts with something else.</returns>
    private static HubColumn? Column(IReadOnlyList<StoredToken> tokens, ref int position, int end, HubUse use)
    {
        const int qualifier = 2;
        var isQualified = position + qualifier < end && tokens[position + 1].IsSymbol(".");
        if (isQualified ? !tokens[position].Text.Equals(use.Alias, StringComparison.OrdinalIgnoreCase) : use.Scope.Relations != 1)
        {
            return null;
        }

        position += isQualified ? qualifier : 0;
        if (position >= end || !tokens[position].IsName)
        {
            return null;
        }

        position++;
        return use.Table.Column(tokens[position - 1].Text);
    }

    /// <summary>Reads the only literal at the end of a condition.</summary>
    /// <param name="tokens">Statement.</param>
    /// <param name="start">First token of the literal.</param>
    /// <param name="end">Token after the condition.</param>
    /// <param name="family">Family of the column, which decides whether the name of a type can stand before the literal.</param>
    /// <returns>Literal as written without its type, or null when the condition continues.</returns>
    private static string? Value(IReadOnlyList<StoredToken> tokens, int start, int end, TypeFamily family)
    {
        if (start + 1 < end && tokens[start + 1].Kind is StoredTokenKind.Literal && IsType(tokens[start], family))
        {
            start++;
        }

        var isNegative = start < end && tokens[start].IsSymbol(Minus);
        var position = isNegative ? start + 1 : start;
        return position + 1 == end && tokens[position].Kind is StoredTokenKind.Word or StoredTokenKind.Literal ? (isNegative ? Minus : string.Empty) + tokens[position].Text : null;
    }

    /// <summary>Recognizes the type before a literal that can be compared with a column.</summary>
    /// <param name="token">Word before the literal.</param>
    /// <param name="family">Family of the column.</param>
    /// <returns>Whether the literal has a type that fits.</returns>
    private static bool IsType(StoredToken token, TypeFamily family) => family switch
    {
        TypeFamily.Date or TypeFamily.Timestamp => token.Is("DATE") || token.Is("TIMESTAMP"),
        TypeFamily.Instant => token.Is(InstantType),
        _ => false,
    };

    /// <summary>Converts a literal to a value of the column.</summary>
    /// <param name="text">Literal as written.</param>
    /// <param name="column">Column.</param>
    /// <param name="comparison">Comparison.</param>
    /// <param name="table">Table.</param>
    /// <returns>The value, or null when the source could compare it differently.</returns>
    private static object? Convert(string text, HubColumn column, FilterOperator comparison, HubTable table)
    {
        if (text is not ['\'', .. var quoted, '\''])
        {
            var isNumber = column.Family is TypeFamily.Integer or TypeFamily.Decimal;
            return isNumber && long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) ? number : null;
        }

        return column.Family switch
        {
            // Sources order text differently, and some ignore case, which only returns more rows for an equal comparison.
            TypeFamily.Text when comparison is FilterOperator.Equal => quoted.Replace("''", "'", StringComparison.Ordinal),
            TypeFamily.Date or TypeFamily.Timestamp when table.Source.Dialect != SqlDialects.Sqlite => Date(quoted, column.Family is TypeFamily.Date),
            TypeFamily.Instant when table.Source.Dialect == SqlDialects.PostgreSql => Instant(quoted),
            _ => null,
        };
    }

    /// <summary>Reads a date.</summary>
    /// <param name="text">Text without quotes.</param>
    /// <param name="isDay">Whether the column has no time.</param>
    /// <returns>The date, or null for other text.</returns>
    private static object? Date(string text, bool isDay)
    {
        if (!DateTime.TryParseExact(text, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
        {
            return null;
        }

        if (!isDay)
        {
            return time;
        }

        return TimeOnly.FromDateTime(time) == TimeOnly.MinValue ? DateOnly.FromDateTime(time) : null;
    }

    /// <summary>Reads a time with an explicit time zone.</summary>
    /// <param name="text">Text without quotes.</param>
    /// <returns>The time, or null for other text.</returns>
    private static DateTimeOffset? Instant(string text) =>
        DateTimeOffset.TryParseExact(text, InstantFormats, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time) ? time : null;
}
