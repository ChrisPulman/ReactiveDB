// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Charts;

/// <summary>Rows to summarize: a table, a view or the result of a query.</summary>
/// <param name="Session">Source.</param>
/// <param name="From">Text that follows FROM in a query.</param>
/// <param name="Columns">Columns.</param>
internal sealed record ProfileTarget(IDataSession Session, string From, IReadOnlyList<ProfileColumn> Columns)
{
    /// <summary>Seed that gives the same sample for the same rows.</summary>
    private const int Seed = 42;

    /// <summary>Position of the first column with a value of the calculation.</summary>
    private const string All = "count(*)";

    /// <summary>Gets the described table, or null for the result of a query.</summary>
    internal TableModel? Table { get; init; }

    /// <summary>Gets the rows that were received, or null to ask the source.</summary>
    internal ChartSource? Received { get; init; }

    /// <summary>Gets a value indicating whether the source has more rows than <see cref="Received"/>, or null for a table.</summary>
    internal bool? IsPart { get; init; }

    /// <summary>Gets the query whose rows are described, or null for a table.</summary>
    internal string? Query { get; private init; }

    /// <summary>Gets a value indicating whether the rows can be read again. A query that also changes data must not run twice.</summary>
    internal bool CanRepeat { get; private init; } = true;

    /// <summary>Gets a value indicating whether another query can name each column. Joined tables often have columns with the same name.</summary>
    internal bool CanFilter { get; private init; } = true;

    /// <summary>Gets a value indicating whether the engine of ReactiveDB runs the queries.</summary>
    internal bool IsEngine => Session is NativeSession or FileSession;

    /// <summary>Gets a query for the number of rows.</summary>
    internal string RowsSql => $"SELECT {All} AS c0 FROM {From}";

    /// <summary>Uses a table or a view.</summary>
    /// <param name="session">Source.</param>
    /// <param name="table">Definition.</param>
    /// <returns>The target.</returns>
    internal static ProfileTarget Of(IDataSession session, TableModel table)
    {
        var columns = new List<ProfileColumn>(table.Columns.Count);
        foreach (var column in table.Columns)
        {
            columns.Add(new(column.Name, column.Type));
        }

        return new(session, session.Dialect.Relation(table.Item), columns) { Table = table };
    }

    /// <summary>Uses the result of a query.</summary>
    /// <param name="session">Source.</param>
    /// <param name="sql">Query.</param>
    /// <param name="received">Rows that were received.</param>
    /// <param name="isPart">Whether the query has more rows.</param>
    /// <returns>The target.</returns>
    internal static ProfileTarget Of(IDataSession session, string sql, ChartSource received, bool isPart)
    {
        var statement = SafeQuery.Statement(sql);
        var canRepeat = SafeQuery.Applies(session, sql);
        return new(session, $"({statement}\n) AS q", Array.ConvertAll(received.Names, static name => new ProfileColumn(name, string.Empty)))
        {
            Received = received,
            IsPart = isPart,
            Query = statement,
            CanRepeat = canRepeat,
            CanFilter = canRepeat && new HashSet<string>(received.Names, StringComparer.OrdinalIgnoreCase).Count == received.Names.Length,
        };
    }

    /// <summary>Finds a column.</summary>
    /// <param name="name">Column name.</param>
    /// <returns>The column. Its type is not known when it is missing.</returns>
    internal ProfileColumn Column(string name)
    {
        foreach (var column in Columns)
        {
            if (column.Name == name)
            {
                return column;
            }
        }

        return new(name, string.Empty);
    }

    /// <summary>Creates a query for a part of the rows.</summary>
    /// <param name="count">Number of rows.</param>
    /// <returns>An even sample where the source offers one, otherwise the first rows.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string SampleSql(int count) => Part("*", count);

    /// <summary>Creates a query for the values of a column.</summary>
    /// <param name="column">Column name.</param>
    /// <param name="count">Number of rows, or zero for all.</param>
    /// <returns>A query with one column.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string ColumnSql(string column, int count) => Part($"{Session.Dialect.Column(column)} AS c0", count);

    /// <summary>Creates a query for the rows with a value.</summary>
    /// <param name="column">Column name.</param>
    /// <param name="value">Value, or null for rows without one.</param>
    /// <returns>A query for an editor.</returns>
    internal string RowsWithSql(string column, object? value)
    {
        var name = Session.Dialect.Column(column);
        var type = Column(column).Type;
        return $"SELECT * FROM {From} WHERE {(value is null ? $"{name} IS NULL" : $"{name} = {Session.Dialect.Literal(value, type is { Length: 0 } ? null : type)}")}";
    }

    /// <summary>Creates a query for the values that more than one row has.</summary>
    /// <param name="column">Column name.</param>
    /// <returns>A query for an editor.</returns>
    internal string RepeatedSql(string column)
    {
        var name = Session.Dialect.Column(column);
        return $"SELECT {name}, {All} AS row_count FROM {From} WHERE {name} IS NOT NULL GROUP BY {name} HAVING {All} > 1 ORDER BY row_count DESC";
    }

    /// <summary>Creates a query for some values of a sorted column.</summary>
    /// <param name="column">Column name.</param>
    /// <param name="places">Positions from zero.</param>
    /// <returns>A query for values and their positions from one.</returns>
    internal string PlacesSql(string column, IEnumerable<long> places)
    {
        var name = Session.Dialect.Column(column);
        var numbers = new List<long>();
        foreach (var place in places)
        {
            numbers.Add(place + 1);
        }

        return $"SELECT c0, c1 FROM (SELECT {name} AS c0, row_number() OVER (ORDER BY {name}) AS c1 FROM {From} WHERE {name} IS NOT NULL) AS r WHERE c1 IN ({string.Join(", ", numbers)})";
    }

    /// <summary>Creates a query for the rows with very small or very large values.</summary>
    /// <param name="column">Column name.</param>
    /// <param name="low">Smallest usual value.</param>
    /// <param name="high">Largest usual value.</param>
    /// <returns>A query for an editor.</returns>
    internal string OutsideSql(string column, double low, double high)
    {
        var name = Session.Dialect.Column(column);
        return $"SELECT * FROM {From} WHERE {name} < {Limit(low)} OR {name} > {Limit(high)} ORDER BY {name}";
    }

    /// <summary>Writes a calculated limit.</summary>
    /// <param name="value">Limit.</param>
    /// <returns>A short decimal for usual numbers, otherwise a real number.</returns>
    private string Limit(double value)
    {
        const double smallest = 1e-6;
        const double largest = 1e15;
        return Session.Dialect.Literal(value == 0 || Math.Abs(value) is >= smallest and < largest ? (decimal)value : value);
    }

    /// <summary>Creates a query for a part of the rows.</summary>
    /// <param name="columns">Selected columns.</param>
    /// <param name="count">Number of rows, or zero for all.</param>
    /// <returns>The query.</returns>
    private string Part(string columns, int count) => (count, IsEngine, Session) switch
    {
        (0, _, _) => $"SELECT {columns} FROM {From}",
        (_, true, _) => $"SELECT {columns} FROM {From} USING SAMPLE {count} ROWS (reservoir, {Seed})",
        (_, _, ProviderSession session) when session.Provider == ProviderDialect.SqlServer => $"SELECT TOP ({count}) {columns} FROM {From}",
        _ => $"SELECT {columns} FROM {From} LIMIT {count}",
    };
}
