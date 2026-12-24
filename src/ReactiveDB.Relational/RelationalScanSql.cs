// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB;

/// <summary>Builds a single parameterized SELECT from structured scan options.</summary>
internal static partial class RelationalScanSql
{
    /// <summary>Limit parameter.</summary>
    private const string LimitName = "@limit";

    /// <summary>Offset parameter.</summary>
    private const string OffsetName = "@offset";

    /// <summary>Captures a query plan before deferred execution.</summary>
    /// <param name="dialect">Provider syntax.</param>
    /// <param name="tableName">Literal table name.</param>
    /// <param name="schema">Literal schema, optional for MySQL.</param>
    /// <param name="options">Scan settings.</param>
    /// <returns>Command text and typed parameters.</returns>
    /// <exception cref="ArgumentException">The window is invalid.</exception>
    internal static (string Sql, IReadOnlyDictionary<string, object?>? Parameters) Build(RelationalDialect dialect, string tableName, string? schema, RelationalScan options)
    {
        Validate(options);
        var table = Quote(dialect, tableName);
        var relation = schema is null && dialect == RelationalDialect.MySql ? table : $"{Quote(dialect, schema!)}.{table}";
        var sql = new StringBuilder("SELECT ");
        if (dialect == RelationalDialect.SqlServer && options.Offset == 0 && options.Limit.HasValue)
        {
            _ = sql.Append("TOP (@limit) ");
        }

        Project(sql, dialect, relation, options.Columns);
        _ = sql.Append(" FROM ").Append(relation);
        var parameters = Filter(sql, dialect, relation, options.Filters);
        parameters = Seek(sql, dialect, relation, options, parameters);

        Sort(sql, dialect, relation, options.OrderBy);
        if (options.Limit.HasValue || options.Offset != 0)
        {
            parameters ??= [];
            Page(sql, dialect, options, parameters);
        }

        return (sql.ToString(), parameters);
    }

    /// <summary>Checks the requested window before building provider commands.</summary>
    /// <param name="options">Scan settings.</param>
    /// <exception cref="ArgumentException">An offset has no ordering.</exception>
    private static void Validate(RelationalScan options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(options.Filters);
        ArgumentNullException.ThrowIfNull(options.OrderBy);
        ArgumentOutOfRangeException.ThrowIfNegative(options.Offset);
        if (options.Limit is { } limit)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit, nameof(options.Limit));
        }

        if (options.Offset > 0 && options.OrderBy.Count == 0)
        {
            throw new ArgumentException("An offset requires ordering.", nameof(options));
        }
    }

    /// <summary>Delimits one component without interpreting dots or wildcard characters.</summary>
    /// <param name="dialect">Provider syntax.</param>
    /// <param name="name">Literal identifier.</param>
    /// <returns>Quoted identifier.</returns>
    /// <exception cref="ArgumentException">The identifier contains a string terminator.</exception>
    private static string Quote(RelationalDialect dialect, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (name.Contains('\0'))
        {
            throw new ArgumentException("Identifiers cannot contain a null character.", nameof(name));
        }

        return dialect switch
        {
            RelationalDialect.MySql => $"`{name.Replace("`", "``", StringComparison.Ordinal)}`",
            RelationalDialect.SqlServer => $"[{name.Replace("]", "]]", StringComparison.Ordinal)}]",
            _ => $"\"{name.Replace("\"", "\"\"", StringComparison.Ordinal)}\"",
        };
    }

    /// <summary>Appends a qualified column list or the default wildcard.</summary>
    /// <param name="sql">Command text.</param>
    /// <param name="dialect">Provider syntax.</param>
    /// <param name="relation">Quoted relation.</param>
    /// <param name="columns">Requested columns.</param>
    /// <exception cref="ArgumentException">The projection is empty or ambiguous.</exception>
    private static void Project(StringBuilder sql, RelationalDialect dialect, string relation, IReadOnlyList<string>? columns)
    {
        if (columns is null)
        {
            _ = sql.Append('*');
            return;
        }

        if (columns.Count == 0)
        {
            throw new ArgumentException("Select at least one column.", nameof(columns));
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < columns.Count; index++)
        {
            var column = columns[index];
            if (!seen.Add(column))
            {
                throw new ArgumentException("Duplicate projected column.", nameof(columns));
            }

            _ = sql.Append(index == 0 ? string.Empty : ", ").Append(relation).Append('.').Append(Quote(dialect, column));
        }
    }

    /// <summary>Appends conjunctive predicates using generated parameter names.</summary>
    /// <param name="sql">Command text.</param>
    /// <param name="dialect">Provider syntax.</param>
    /// <param name="relation">Quoted relation.</param>
    /// <param name="filters">Predicates in input order.</param>
    /// <returns>Bound values, or null if none are needed.</returns>
    private static Dictionary<string, object?>? Filter(StringBuilder sql, RelationalDialect dialect, string relation, IReadOnlyList<RelationalFilter> filters)
    {
        Dictionary<string, object?>? parameters = null;
        for (var index = 0; index < filters.Count; index++)
        {
            var filter = filters[index];
            ArgumentNullException.ThrowIfNull(filter);
            _ = sql.Append(index == 0 ? " WHERE " : " AND ").Append(relation).Append('.').Append(Quote(dialect, filter.Column));
            var comparison = Operator(filter.Comparison);
            if (filter.Value is null or DBNull)
            {
                _ = sql.Append(NullOperator(filter.Comparison));
                continue;
            }

            var name = string.Create(CultureInfo.InvariantCulture, $"@p{index}");
            _ = sql.Append(comparison).Append(name);
            parameters ??= [];
            parameters.Add(name, filter.Value);
        }

        return parameters;
    }

    /// <summary>Maps a closed comparison set to SQL.</summary>
    /// <param name="comparison">Comparison kind.</param>
    /// <returns>SQL operator.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Unknown comparison.</exception>
    private static string Operator(RelationalComparison comparison) => comparison switch
    {
        RelationalComparison.Equal => " = ",
        RelationalComparison.NotEqual => " <> ",
        RelationalComparison.LessThan => " < ",
        RelationalComparison.LessThanOrEqual => " <= ",
        RelationalComparison.GreaterThan => " > ",
        RelationalComparison.GreaterThanOrEqual => " >= ",
        _ => throw new ArgumentOutOfRangeException(nameof(comparison)),
    };

    /// <summary>Maps equality tests on database nulls.</summary>
    /// <param name="comparison">Comparison kind.</param>
    /// <returns>SQL null predicate.</returns>
    /// <exception cref="ArgumentException">Ordering with null is undefined.</exception>
    private static string NullOperator(RelationalComparison comparison) => comparison switch
    {
        RelationalComparison.Equal => " IS NULL",
        RelationalComparison.NotEqual => " IS NOT NULL",
        _ => throw new ArgumentException("Only equality comparisons support null.", nameof(comparison)),
    };

    /// <summary>Appends qualified sort keys in priority order.</summary>
    /// <param name="sql">Command text.</param>
    /// <param name="dialect">Provider syntax.</param>
    /// <param name="relation">Quoted relation.</param>
    /// <param name="keys">Ordering keys.</param>
    /// <exception cref="ArgumentException">A key is repeated.</exception>
    private static void Sort(StringBuilder sql, RelationalDialect dialect, string relation, IReadOnlyList<RelationalOrder> keys)
    {
        if (keys.Count == 0)
        {
            return;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < keys.Count; index++)
        {
            var key = keys[index];
            ArgumentNullException.ThrowIfNull(key);
            if (!seen.Add(key.Column))
            {
                throw new ArgumentException("Duplicate ordering column.", nameof(keys));
            }

            _ = sql.Append(index == 0 ? " ORDER BY " : ", ").Append(relation).Append('.').Append(Quote(dialect, key.Column)).Append(key.Descending ? " DESC" : " ASC");
        }
    }

    /// <summary>Appends the provider-specific window and binds its values.</summary>
    /// <param name="sql">Command text.</param>
    /// <param name="dialect">Provider syntax.</param>
    /// <param name="options">Validated window.</param>
    /// <param name="parameters">Command parameters.</param>
    private static void Page(StringBuilder sql, RelationalDialect dialect, RelationalScan options, Dictionary<string, object?> parameters)
    {
        if (options.Limit is { } limit)
        {
            parameters.Add(LimitName, limit);
        }

        if (options.Offset != 0)
        {
            parameters.Add(OffsetName, options.Offset);
        }

        if (dialect == RelationalDialect.SqlServer)
        {
            if (options.Offset != 0)
            {
                _ = sql.Append(" OFFSET @offset ROWS");
                if (options.Limit.HasValue)
                {
                    _ = sql.Append(" FETCH NEXT @limit ROWS ONLY");
                }
            }

            return;
        }

        _ = sql.Append(options.Limit.HasValue ? " LIMIT @limit" : dialect switch
        {
            RelationalDialect.Sqlite => " LIMIT -1",
            RelationalDialect.MySql => " LIMIT 18446744073709551615",
            _ => string.Empty,
        });
        if (options.Offset != 0)
        {
            _ = sql.Append(" OFFSET @offset");
        }
    }
}
