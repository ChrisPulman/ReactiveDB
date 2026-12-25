// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Guides;

/// <summary>Writes the SQL that answers a question.</summary>
internal sealed class QuestionSql
{
    /// <summary>Start of a query.</summary>
    private const string Select = "SELECT ";

    /// <summary>Separator between conditions that must all hold.</summary>
    private const string And = " AND ";

    /// <summary>Separator between the columns of the answer.</summary>
    private const string NextLine = ",\n  ";

    /// <summary>Source of the tables.</summary>
    private readonly GuideSource _source;

    /// <summary>Expressions of the source.</summary>
    private readonly SqlParts _parts;

    /// <summary>Question with at least one column.</summary>
    private readonly Question _question;

    /// <summary>Definitions by the names within the question.</summary>
    private readonly IReadOnlyDictionary<string, TableModel> _tables;

    /// <summary>Names of columns that are renamed first, because ReactiveDB cannot read them from a named table.</summary>
    private readonly Dictionary<QuestionColumn, string> _renamed = [];

    /// <summary>Queries that filter or rename a table before it is joined.</summary>
    private readonly List<string> _prepared = [];

    /// <summary>Initializes a new instance of the <see cref="QuestionSql"/> class.</summary>
    /// <param name="source">Source.</param>
    /// <param name="question">Question.</param>
    /// <param name="tables">Definitions by the names within the question.</param>
    private QuestionSql(GuideSource source, Question question, IReadOnlyDictionary<string, TableModel> tables)
    {
        _source = source;
        _parts = new(source.Flavor, source.Dialect);
        _tables = tables;
        _question = question.Fields.Count == 0 && question.Tables.Count > 1 ? question with { Fields = new QuestionColumns(source, question, tables).Fields() } : question;
    }

    /// <summary>Gets a value indicating whether the question is about one table, so that columns need no table name.</summary>
    private bool IsSingle => _question.Tables.Count == 1;

    /// <summary>Writes a question.</summary>
    /// <param name="source">Source.</param>
    /// <param name="question">Question.</param>
    /// <param name="tables">Definitions by the names within the question.</param>
    /// <param name="isView">Whether the query becomes a view, whose rows have no order unless they are limited.</param>
    /// <returns>One query without a semicolon.</returns>
    /// <exception cref="ArgumentException">The question is not complete. The message can be shown as it is.</exception>
    internal static string Write(GuideSource source, Question question, IReadOnlyDictionary<string, TableModel> tables, bool isView = false)
    {
        Require.That(question.Tables.Count != 0, "Choose a table.");
        foreach (var table in question.Tables)
        {
            var isKnown = tables.TryGetValue(table.Alias, out var model);
            Require.That(isKnown, $"{table.Name} does not exist any more.");
            Require.That(model is { Columns.Count: not 0 }, $"{table.Name} has no columns. {model?.ReadOnlyReason}".TrimEnd());
        }

        return new QuestionSql(source, question, tables).Write(isView);
    }

    /// <summary>Compares an expression with typed values.</summary>
    /// <param name="value">SQL expression.</param>
    /// <param name="comparison">Comparison.</param>
    /// <param name="literals">SQL literals.</param>
    /// <returns>The SQL condition.</returns>
    /// <exception cref="ArgumentException">The comparison needs more values, or it cannot be used with a calculated value.</exception>
    private static string Compare(string value, FilterOperator comparison, string[] literals)
    {
        if (comparison is FilterOperator.IsEmpty or FilterOperator.IsNotEmpty)
        {
            return comparison is FilterOperator.IsEmpty ? $"{value} IS NULL" : $"{value} IS NOT NULL";
        }

        Require.That(literals.Length > (comparison is FilterOperator.Between ? 1 : 0), "Enter a value for every condition.");
        return comparison switch
        {
            FilterOperator.Between => $"{value} BETWEEN {literals[0]}{And}{literals[1]}",
            FilterOperator.OneOf => $"{value} IN ({string.Join(SqlList.Comma, literals)})",
            FilterOperator.Equal => $"{value} = {literals[0]}",
            FilterOperator.NotEqual => $"{value} <> {literals[0]}",
            FilterOperator.Less => $"{value} < {literals[0]}",
            FilterOperator.LessOrEqual => $"{value} <= {literals[0]}",
            FilterOperator.Greater => $"{value} > {literals[0]}",
            FilterOperator.GreaterOrEqual => $"{value} >= {literals[0]}",
            _ => throw new ArgumentException("A total or calculation can only be compared with a number."),
        };
    }

    /// <summary>Selects the words before a table.</summary>
    /// <param name="isFirst">Whether it is the first table.</param>
    /// <param name="keeps">Whether earlier rows without a partner stay.</param>
    /// <returns>Words with a space after them.</returns>
    private static string JoinWord(bool isFirst, bool keeps)
    {
        if (isFirst)
        {
            return "FROM ";
        }

        return keeps ? "\nLEFT JOIN " : "\nJOIN ";
    }

    /// <summary>Makes a name of the answer different from the earlier ones.</summary>
    /// <param name="label">Requested name.</param>
    /// <param name="used">Names in use. The new name is added.</param>
    /// <returns>The name.</returns>
    private static string Unique(string label, HashSet<string> used)
    {
        var candidate = label;
        for (var suffix = 2; !used.Add(candidate); suffix++)
        {
            candidate = $"{label} {suffix.ToString(CultureInfo.InvariantCulture)}";
        }

        return candidate;
    }

    /// <summary>Writes the question.</summary>
    /// <param name="isView">Whether the query becomes a view.</param>
    /// <returns>One query without a semicolon.</returns>
    private string Write(bool isView)
    {
        var filters = IsSingle ? ColumnFilters(_question.Tables[0].Alias) : [];
        var sources = IsSingle ? From(_question.Tables[0], filters) : Joins();
        var conditions = Conditions(false);
        var sql = new StringBuilder();
        _ = sql.Append(Select).Append(_question is { IsDistinct: true, HasTotals: false } ? "DISTINCT " : string.Empty).Append(_parts.Top(_question.Limit)).Append(Columns());
        _ = sql.Append('\n').Append(sources);
        if (conditions.Count != 0)
        {
            _ = sql.Append(filters.Count != 0 ? "\n  AND " : "\nWHERE ").AppendJoin(And, conditions);
        }

        AppendGroups(sql);
        if (!isView || _question.Limit != 0)
        {
            AppendOrder(sql);
        }

        _ = sql.Append(_parts.Limit(_question.Limit));
        return _prepared.Count == 0 ? sql.ToString() : $"WITH {string.Join(",\n", _prepared)}\n{sql}";
    }

    /// <summary>Writes the columns of the answer.</summary>
    /// <returns>The list after SELECT.</returns>
    private string Columns()
    {
        if (_question.Fields.Count == 0)
        {
            return "*";
        }

        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return SqlList.Join(_question.Fields, field => $"{Value(field)} AS {_parts.Dialect.Column(Unique(field.Label, used))}", NextLine);
    }

    /// <summary>Writes the value of a column of the answer.</summary>
    /// <param name="field">Column of the answer.</param>
    /// <returns>The SQL expression.</returns>
    private string Value(QuestionField field)
    {
        if (field.Total is TotalKind.Rows)
        {
            return _parts.Total(TotalKind.Rows, string.Empty);
        }

        var value = field switch
        {
            { Column: { } column } => Name(column),
            { Calculation: { } calculation } => _parts.Calculate(calculation.Kind, Name(calculation.Left), calculation.Right is { } right ? Name(right) : SqlParts.Number(calculation.Number)),
            _ => SqlFormula.Check(field.Formula),
        };
        value = _parts.Period(value, field.Period);
        return field.Total is TotalKind.None ? value : _parts.Total(field.Total, value);
    }

    /// <summary>Writes a column where it is read.</summary>
    /// <param name="column">Column.</param>
    /// <returns>The SQL expression.</returns>
    private string Name(QuestionColumn column) => IsSingle
        ? _parts.Dialect.Column(column.Name)
        : _parts.Member(column.Table, _renamed.GetValueOrDefault(column, column.Name));

    /// <summary>Writes the tables with their connections, and prepares those with conditions.</summary>
    /// <returns>The FROM clause.</returns>
    private string Joins()
    {
        var sql = new StringBuilder();
        foreach (var table in JoinPlan.Order(_question, _tables))
        {
            var filters = ColumnFilters(table.Alias);
            var rejects = filters.Exists(static filter => filter.Operator is not FilterOperator.IsEmpty);
            var keeps = table.KeepsAll && !rejects;
            var relation = Prepare(table, keeps ? [] : filters);
            _ = sql.Append(JoinWord(sql.Length == 0, keeps)).Append(relation).Append(" AS ").Append(_parts.Alias(table.Alias));
            if (table.Links.Count != 0)
            {
                _ = sql.Append(" ON ").Append(SqlList.Join(table.Links, link => $"{Name(link.Left)} = {Name(new(table.Alias, link.Column))}", And));
            }
        }

        return sql.ToString();
    }

    /// <summary>Filters or renames a table before it is joined.</summary>
    /// <param name="table">Table.</param>
    /// <param name="filters">Conditions on its columns.</param>
    /// <returns>The relation, or the name of the prepared query.</returns>
    private string Prepare(QuestionTable table, List<ColumnFilter> filters)
    {
        var model = _tables[table.Alias];
        var needed = Needed(table.Alias, model);
        var renames = _parts.Flavor is SqlFlavor.Native && needed.Exists(static name => !SqlName.IsSimple(name));
        if (filters.Count == 0 && !renames)
        {
            return _parts.Dialect.Relation(model.Item);
        }

        var names = renames ? SqlName.SimpleAll(needed) : [.. needed];
        var columns = new string[needed.Count];
        for (var index = 0; index < columns.Length; index++)
        {
            columns[index] = _parts.Dialect.Column(needed[index]);
            if (names[index] == needed[index])
            {
                continue;
            }

            columns[index] += $" AS {names[index]}";
            _renamed[new(table.Alias, needed[index])] = names[index];
        }

        var name = _parts.Alias($"{table.Alias}_rows");
        _prepared.Add($"{name} AS (\n  {Select}{string.Join(SqlList.Comma, columns)}\n  {From(table, filters)}\n)");
        return name;
    }

    /// <summary>Lists the columns of a table that the question reads.</summary>
    /// <param name="alias">Name of the table within the question.</param>
    /// <param name="model">Definition.</param>
    /// <returns>Column names in the order of the table, or every column when a formula could read any of them.</returns>
    private List<string> Needed(string alias, TableModel model)
    {
        var used = new HashSet<string>(StringComparer.Ordinal);
        var all = false;
        foreach (var field in _question.Fields)
        {
            all |= field.Formula is not null;
            Add(field.Uses());
        }

        foreach (var table in _question.Tables)
        {
            foreach (var link in table.Links)
            {
                Add([link.Left, new(table.Alias, link.Column)]);
            }
        }

        var result = new List<string>(model.Columns.Count);
        foreach (var column in model.Columns)
        {
            if (all || used.Contains(column.Name))
            {
                result.Add(column.Name);
            }
        }

        // A table that only limits the rows of the others still needs one column.
        return result.Count == 0 ? [model.Columns[0].Name] : result;

        void Add(IReadOnlyList<QuestionColumn> columns)
        {
            foreach (var column in columns)
            {
                if (column.Table == alias)
                {
                    _ = used.Add(column.Name);
                }
            }
        }
    }

    /// <summary>Converts the conditions on the columns of a table.</summary>
    /// <param name="alias">Name of the table within the question.</param>
    /// <returns>Typed conditions.</returns>
    /// <exception cref="ArgumentException">A column is missing or a value does not suit it.</exception>
    private List<ColumnFilter> ColumnFilters(string alias)
    {
        var result = new List<ColumnFilter>();
        foreach (var filter in _question.Filters)
        {
            if (filter.Column is not { } column || column.Table != alias)
            {
                continue;
            }

            var model = _tables[alias].Column(column.Name) ?? throw new ArgumentException($"{column.Name} does not exist any more.");
            result.AddRange(FilterValues.Convert(_source, model, filter));
        }

        return result;
    }

    /// <summary>Writes the source of the rows of a table with its conditions, which only the dialect can write.</summary>
    /// <param name="table">Table.</param>
    /// <param name="filters">Typed conditions.</param>
    /// <returns>The FROM and WHERE clauses.</returns>
    private string From(QuestionTable table, List<ColumnFilter> filters)
    {
        var model = _tables[table.Alias];
        var first = model.Columns[0];
        var sql = _parts.Dialect.Select(new(model with { Columns = [first] }, filters, []));
        return sql[(Select.Length + _parts.Dialect.Column(first.Name).Length + 1)..];
    }

    /// <summary>Writes the conditions that apply after the tables were joined or the groups were formed.</summary>
    /// <param name="totals">Whether to write those on totals instead of the others.</param>
    /// <returns>SQL conditions.</returns>
    private List<string> Conditions(bool totals)
    {
        var result = new List<string>();
        foreach (var filter in _question.Filters)
        {
            if ((totals ? null : MissingPartner(filter)) is { } missing)
            {
                result.Add(missing);
            }

            if (filter.Label is not { } label || _question.IndexOf(label) is not (var index and >= 0) || (_question.Fields[index].Total is TotalKind.None) == totals)
            {
                continue;
            }

            var field = _question.Fields[index];
            var value = field is { Total: TotalKind.None, Column: null } ? $"({Value(field)})" : Value(field);
            result.Add(Compare(value, filter.Operator, SqlList.Map(filter.Values, text => Literal(field, text))));
        }

        return result;
    }

    /// <summary>Writes the condition that finds rows without a partner, which only exists after the tables were joined.</summary>
    /// <param name="filter">Condition.</param>
    /// <returns>The SQL condition, or null for every other condition.</returns>
    private string? MissingPartner(QuestionFilter filter) =>
        filter is { Column: { } column, Operator: FilterOperator.IsEmpty } && !IsSingle && _question.Table(column.Table) is { KeepsAll: true } ? $"{Name(column)} IS NULL" : null;

    /// <summary>Writes the value that a total or calculation is compared with.</summary>
    /// <param name="field">Column of the answer.</param>
    /// <param name="text">Value without regional formats.</param>
    /// <returns>The SQL literal.</returns>
    /// <exception cref="ArgumentException">The value is not a number, although one is needed.</exception>
    private string Literal(QuestionField field, string text)
    {
        if (field is { Column: { } column, Total: TotalKind.Minimum or TotalKind.Maximum } && _tables[column.Table].Column(column.Name) is { } model)
        {
            return _parts.Dialect.Literal(FilterValues.Convert(_source, model, new(FilterOperator.OneOf, [text]))[0].Values[0], model.Type);
        }

        if (field is { Total: TotalKind.None, Calculation.Kind: CalculationKind.Join })
        {
            return _parts.Dialect.Literal(text);
        }

        Require.That(decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number), $"{field.Label}: Enter a number.");
        return SqlParts.Number(number);
    }

    /// <summary>Appends the groups of the totals.</summary>
    /// <param name="sql">Destination.</param>
    private void AppendGroups(StringBuilder sql)
    {
        if (!_question.HasTotals)
        {
            return;
        }

        var groups = Groups();
        if (groups.Count != 0)
        {
            _ = sql.Append("\nGROUP BY ").Append(SqlList.Join(groups, index => _parts.Flavor is SqlFlavor.SqlServer ? Value(_question.Fields[index]) : SqlParts.Whole(index + 1)));
        }

        var conditions = Conditions(true);
        if (conditions.Count != 0)
        {
            _ = sql.Append("\nHAVING ").AppendJoin(And, conditions);
        }
    }

    /// <summary>Lists the columns of the answer that form the groups.</summary>
    /// <returns>Positions.</returns>
    private List<int> Groups()
    {
        var result = new List<int>(_question.Fields.Count);
        for (var index = 0; index < _question.Fields.Count; index++)
        {
            if (_question.Fields[index].Total is TotalKind.None)
            {
                result.Add(index);
            }
        }

        return result;
    }

    /// <summary>Appends the order of the answer. Groups are sorted by their names unless the question tells otherwise.</summary>
    /// <param name="sql">Destination.</param>
    private void AppendOrder(StringBuilder sql)
    {
        var keys = new List<string>();
        foreach (var sort in _question.Sorts)
        {
            if (SortKey(sort.Label) is { } key)
            {
                keys.Add(sort.Descending ? _parts.Descending(key) : key);
            }
        }

        if (keys.Count == 0 && _question.HasTotals)
        {
            keys.AddRange(SqlList.Map(Groups(), static index => SqlParts.Whole(index + 1)));
        }

        if (keys.Count != 0)
        {
            _ = sql.Append("\nORDER BY ").AppendJoin(SqlList.Comma, keys);
        }
    }

    /// <summary>Finds what a sort key names.</summary>
    /// <param name="label">Name in the answer.</param>
    /// <returns>The position in the answer, the column of a whole table, or null when it does not exist.</returns>
    private string? SortKey(string label)
    {
        if (_question.IndexOf(label) is var index and >= 0)
        {
            return SqlParts.Whole(index + 1);
        }

        return IsSingle && _question.Fields.Count == 0 ? _parts.Dialect.Column(label) : null;
    }
}
