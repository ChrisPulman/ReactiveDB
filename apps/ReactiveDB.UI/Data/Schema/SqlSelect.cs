// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Writes filtered, ordered and paged reads for every source.</summary>
internal static class SqlSelect
{
    /// <summary>Largest number of columns that order the rows of a relation without a key.</summary>
    private const int MaximumOrder = 16;

    /// <summary>Values of a range.</summary>
    private const int RangeValues = 2;

    /// <summary>Condition that no row meets.</summary>
    private const string Nothing = "1 = 0";

    /// <summary>Separator between conditions that must all hold.</summary>
    private const string And = " AND ";

    /// <summary>Separator between alternatives.</summary>
    private const string Or = " OR ";

    /// <summary>Escape character of text patterns.</summary>
    private const char Escape = '!';

    /// <summary>Writes a read.</summary>
    /// <param name="syntax">Source syntax.</param>
    /// <param name="query">Rows to read.</param>
    /// <param name="offset">Rows to skip.</param>
    /// <param name="count">Rows to return, or zero for all.</param>
    /// <returns>A statement without a trailing semicolon.</returns>
    internal static string Select(SelectSyntax syntax, TableQuery query, long offset, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        var sql = new StringBuilder("SELECT ");
        var columns = query.Shown ?? query.Table.Columns;
        _ = columns.Count == 0 ? sql.Append('*') : sql.Append(SqlList.Join(columns, column => syntax.Shown(column) ?? syntax.Column(column.Name)));
        AppendSource(sql, syntax, query);
        var isPage = offset != 0 || count != 0;
        var order = Order(syntax, query, isPage);
        if (order.Count != 0)
        {
            _ = sql.Append(" ORDER BY ").AppendJoin(SqlList.Comma, order);
        }

        return isPage ? sql.Append(syntax.Paging(order.Count != 0, offset, count)).ToString() : sql.ToString();
    }

    /// <summary>Writes a count.</summary>
    /// <param name="syntax">Source syntax.</param>
    /// <param name="query">Rows to count.</param>
    /// <returns>A statement that returns one number.</returns>
    internal static string Count(SelectSyntax syntax, TableQuery query)
    {
        var sql = new StringBuilder($"SELECT {syntax.Counter} AS n");
        AppendSource(sql, syntax, query);
        return sql.ToString();
    }

    /// <summary>Appends the relation and its conditions.</summary>
    /// <param name="sql">Destination.</param>
    /// <param name="syntax">Source syntax.</param>
    /// <param name="query">Rows to read.</param>
    private static void AppendSource(StringBuilder sql, SelectSyntax syntax, TableQuery query)
    {
        var relation = syntax.Relation(query.Table.Item);
        var seek = syntax.Seek(query);
        var first = new List<string>(seek.Count);
        var conditions = new List<string>(query.Filters.Count + 1);
        foreach (var filter in query.Filters)
        {
            var target = SqlList.Contains(seek, filter) ? first : conditions;
            target.Add(Condition(syntax, filter));
        }

        if (!string.IsNullOrEmpty(query.Find))
        {
            conditions.Add(Find(syntax, query.Table.Columns, query.Find));
        }

        if (first.Count != 0 && conditions.Count != 0)
        {
            relation = $"(SELECT * FROM {relation} WHERE {string.Join(And, first)}) AS q";
            first.Clear();
        }

        first.AddRange(conditions);
        _ = sql.Append(" FROM ").Append(relation);
        if (first.Count != 0)
        {
            _ = sql.Append(" WHERE ").AppendJoin(And, first);
        }
    }

    /// <summary>Writes one condition.</summary>
    /// <param name="syntax">Source syntax.</param>
    /// <param name="filter">Condition.</param>
    /// <returns>The SQL condition.</returns>
    private static string Condition(SelectSyntax syntax, ColumnFilter filter)
    {
        var column = filter.Column;
        var (name, type) = Operand(syntax, column);
        return filter.Operator switch
        {
            FilterOperator.IsEmpty when filter.Values is [{ } blank] => $"({name} IS NULL{Or}{name} = {syntax.Literal(blank, type)})",
            FilterOperator.IsNotEmpty when filter.Values is [{ } blank] => $"{name} <> {syntax.Literal(blank, type)}",
            FilterOperator.IsEmpty => $"{name} IS NULL",
            FilterOperator.IsNotEmpty => $"{name} IS NOT NULL",
            FilterOperator.OneOf => OneOf(name, column, filter.Values, value => syntax.Literal(value, type)),
            FilterOperator.Between => Between(name, Value(filter, 0, RangeValues), Value(filter, 1, RangeValues), value => syntax.Literal(value, type)),
            FilterOperator.Contains => Matches(syntax, column, $"%{Pattern(syntax, Value(filter))}%"),
            FilterOperator.StartsWith => Matches(syntax, column, $"{Pattern(syntax, Value(filter))}%"),
            FilterOperator.EndsWith => Matches(syntax, column, $"%{Pattern(syntax, Value(filter))}"),
            FilterOperator.Equal when Value(filter) is null => $"{name} IS NULL",
            FilterOperator.NotEqual when Value(filter) is null => $"{name} IS NOT NULL",
            FilterOperator.NotEqual when !column.Required => $"({name} <> {syntax.Literal(Value(filter), type)} OR {name} IS NULL)",
            _ => $"{name} {Comparison(filter.Operator)} {syntax.Literal(Value(filter), type)}",
        };
    }

    /// <summary>Selects a comparison symbol.</summary>
    /// <param name="comparison">Comparison.</param>
    /// <returns>The SQL operator.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The operator does not compare with one value.</exception>
    private static string Comparison(FilterOperator comparison) => comparison switch
    {
        FilterOperator.Equal => "=",
        FilterOperator.NotEqual => "<>",
        FilterOperator.Less => "<",
        FilterOperator.LessOrEqual => "<=",
        FilterOperator.Greater => ">",
        FilterOperator.GreaterOrEqual => ">=",
        _ => throw new ArgumentOutOfRangeException(nameof(comparison)),
    };

    /// <summary>Selects the expression and type used to compare a column.</summary>
    /// <param name="syntax">Source syntax.</param>
    /// <param name="column">Column.</param>
    /// <returns>The expression and the type of its literals.</returns>
    private static (string Expression, string? Type) Operand(SelectSyntax syntax, ColumnModel column) =>
        syntax.Comparable(column) ?? (syntax.Column(column.Name), column.Type.Length == 0 ? null : column.Type);

    /// <summary>Reads a filter value.</summary>
    /// <param name="filter">Condition.</param>
    /// <param name="index">Value position.</param>
    /// <param name="count">Values the condition needs.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentException">The source cannot do what is asked. The message can be shown as it is.</exception>
    private static object? Value(ColumnFilter filter, int index = 0, int count = 1) => filter.Values.Count >= count
        ? filter.Values[index]
        : throw new ArgumentException(count == 1 ? $"Enter a value for {filter.Column.Name}." : $"Enter two values for {filter.Column.Name}.");

    /// <summary>Writes a list condition. A missing value matches missing values.</summary>
    /// <param name="name">Column expression.</param>
    /// <param name="column">Column.</param>
    /// <param name="values">Accepted values.</param>
    /// <param name="literal">Formats a value.</param>
    /// <returns>The SQL condition.</returns>
    private static string OneOf(string name, ColumnModel column, IReadOnlyList<object?> values, Func<object?, string> literal)
    {
        var literals = new List<string>(values.Count);
        foreach (var value in values)
        {
            if (value is not null)
            {
                literals.Add(literal(value));
            }
        }

        var acceptsMissing = literals.Count != values.Count && !column.Required;
        if (literals.Count == 0)
        {
            return acceptsMissing ? $"{name} IS NULL" : Nothing;
        }

        var condition = $"{name} IN ({string.Join(SqlList.Comma, literals)})";
        return acceptsMissing ? $"({condition}{Or}{name} IS NULL)" : condition;
    }

    /// <summary>Writes a range condition. A missing bound leaves that side open.</summary>
    /// <param name="name">Column expression.</param>
    /// <param name="from">Smallest value, or null.</param>
    /// <param name="to">Largest value, or null.</param>
    /// <param name="literal">Formats a value.</param>
    /// <returns>The SQL condition.</returns>
    private static string Between(string name, object? from, object? to, Func<object?, string> literal) => (from, to) switch
    {
        (null, null) => $"{name} IS NOT NULL",
        (null, _) => $"{name} <= {literal(to)}",
        (_, null) => $"{name} >= {literal(from)}",
        _ => $"{name} >= {literal(from)}{And}{name} <= {literal(to)}",
    };

    /// <summary>Writes a text condition.</summary>
    /// <param name="syntax">Source syntax.</param>
    /// <param name="column">Column.</param>
    /// <param name="pattern">Escaped pattern.</param>
    /// <returns>The SQL condition.</returns>
    /// <exception cref="ArgumentException">The source cannot do what is asked. The message can be shown as it is.</exception>
    private static string Matches(SelectSyntax syntax, ColumnModel column, string pattern) => syntax.Text(column) is { } text
        ? Matches(syntax, text, pattern)
        : throw new ArgumentException($"{column.Name} cannot be searched as text.");

    /// <summary>Compares text with a pattern.</summary>
    /// <param name="syntax">Source syntax.</param>
    /// <param name="text">Text expression.</param>
    /// <param name="pattern">Escaped pattern.</param>
    /// <returns>The SQL condition.</returns>
    private static string Matches(SelectSyntax syntax, string text, string pattern) => $"{text} {syntax.Like} {syntax.Literal(pattern, null)} ESCAPE '{Escape}'";

    /// <summary>Escapes a value for a pattern.</summary>
    /// <param name="syntax">Source syntax.</param>
    /// <param name="value">Value to find.</param>
    /// <returns>Text without active wildcards.</returns>
    private static string Pattern(SelectSyntax syntax, object? value)
    {
        var text = CellText.Format(value);
        if (!text.AsSpan().ContainsAny(syntax.Wildcards))
        {
            return text;
        }

        var result = new StringBuilder(text.Length + 1);
        foreach (var character in text)
        {
            _ = (syntax.Wildcards.Contains(character, StringComparison.Ordinal) ? result.Append(Escape) : result).Append(character);
        }

        return result.ToString();
    }

    /// <summary>Searches every readable column.</summary>
    /// <param name="syntax">Source syntax.</param>
    /// <param name="columns">Columns.</param>
    /// <param name="text">Text to find.</param>
    /// <returns>The SQL condition.</returns>
    private static string Find(SelectSyntax syntax, IReadOnlyList<ColumnModel> columns, string text)
    {
        var pattern = $"%{Pattern(syntax, text)}%";
        var conditions = new List<string>(columns.Count);
        foreach (var column in columns)
        {
            if (syntax.Text(column) is { } expression)
            {
                conditions.Add(Matches(syntax, expression, pattern));
            }
        }

        return conditions.Count switch
        {
            0 => Nothing,
            1 => conditions[0],
            _ => $"({string.Join(Or, conditions)})",
        };
    }

    /// <summary>Lists the sort keys, ending with the row key so that equal rows keep their position between pages.</summary>
    /// <param name="syntax">Source syntax.</param>
    /// <param name="query">Rows to read.</param>
    /// <param name="isPage">Whether only a part is read.</param>
    /// <returns>SQL sort keys.</returns>
    private static List<string> Order(SelectSyntax syntax, TableQuery query, bool isPage)
    {
        var table = query.Table;
        var result = new List<string>(query.Sort.Count + 1);
        var used = new HashSet<string>(query.Sort.Count + 1);
        foreach (var sort in query.Sort)
        {
            if (used.Add(sort.Column))
            {
                result.Add(SortKey(syntax, table, sort.Column) + (sort.Descending ? " DESC" : string.Empty));
            }
        }

        if (result.Count != 0)
        {
            AddTieBreaker(syntax, table, used, result);
        }
        else if (isPage)
        {
            result.AddRange(syntax.PageOrder(table));
        }

        return result;
    }

    /// <summary>Adds sort keys that distinguish equal rows: the row key, the physical address or the remaining columns.</summary>
    /// <param name="syntax">Source syntax.</param>
    /// <param name="table">Relation.</param>
    /// <param name="used">Columns that are already sorted.</param>
    /// <param name="result">SQL sort keys.</param>
    private static void AddTieBreaker(SelectSyntax syntax, TableModel table, HashSet<string> used, List<string> result)
    {
        var key = table.RowKey;
        foreach (var name in key)
        {
            if (used.Add(name))
            {
                result.Add(SortKey(syntax, table, name));
            }
        }

        if (key.Count != 0)
        {
            return;
        }

        if (syntax.Address(table) is { } address)
        {
            result.Add(address);
            return;
        }

        foreach (var column in table.Columns)
        {
            if (result.Count < MaximumOrder && syntax.IsOrderable(column) && used.Add(column.Name))
            {
                result.Add(SortKey(syntax, table, column.Name));
            }
        }
    }

    /// <summary>Writes the expression that sorts a column.</summary>
    /// <param name="syntax">Source syntax.</param>
    /// <param name="table">Relation.</param>
    /// <param name="name">Column name.</param>
    /// <returns>The SQL expression.</returns>
    private static string SortKey(SelectSyntax syntax, TableModel table, string name) => table.Column(name) is { } column ? Operand(syntax, column).Expression : syntax.Column(name);
}
