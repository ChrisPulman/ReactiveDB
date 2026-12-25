// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>Creates a table with the columns and rows of a query.</summary>
internal static class QueryTable
{
    /// <summary>Name of the query inside the statement.</summary>
    private const string Alias = "result";

    /// <summary>Writes the statement.</summary>
    /// <param name="dialect">Rules of the source.</param>
    /// <param name="item">New table.</param>
    /// <param name="sql">Query.</param>
    /// <param name="hasRows">Whether the rows are copied too.</param>
    /// <returns>The steps.</returns>
    /// <exception cref="ArgumentException">The query cannot fill a table.</exception>
    internal static IReadOnlyList<DesignStep> Write(ISqlDialect dialect, CatalogItem item, string sql, bool hasRows)
    {
        // The dialect rejects names that it cannot create.
        _ = dialect.Declared(item.Name);
        var query = Query(sql);
        var relation = dialect.Relation(item);
        var statement = dialect == SqlDialects.SqlServer
            ? $"SELECT * INTO {relation} FROM (\n{Plain(query)}\n) AS {Alias}{(hasRows ? string.Empty : " WHERE 1 = 0")}"
            : $"CREATE TABLE {relation} AS\n{(hasRows ? query : $"SELECT * FROM (\n{query}\n) AS {Alias} LIMIT 0")}";
        return [new(statement, hasRows ? $"Create table {item.Name} and copy the rows of the query" : $"Create table {item.Name} with the columns of the query")];
    }

    /// <summary>Checks that a text is one query.</summary>
    /// <param name="sql">Text.</param>
    /// <returns>The query without its final semicolon.</returns>
    /// <exception cref="ArgumentException">The text is not one query.</exception>
    internal static string Query(string sql)
    {
        var statements = SqlScript.Split(sql);
        return statements.Count == 1 && SqlScript.IsReadOnly(statements[0]) ? statements[0] : throw new ArgumentException("Enter one query, such as SELECT * FROM orders.");
    }

    /// <summary>Checks that SQL Server accepts a query inside another one.</summary>
    /// <param name="query">Query.</param>
    /// <returns>The query.</returns>
    /// <exception cref="ArgumentException">The query is sorted or starts with a common table expression.</exception>
    private static string Plain(string query)
    {
        var tokens = new SqlTokens(query);
        var isFirst = true;
        while (tokens.MoveNext())
        {
            if ((isFirst && tokens.Is("WITH")) || (tokens.Depth == 0 && tokens.Is("ORDER")))
            {
                throw new ArgumentException("SQL Server cannot create a table from a sorted query, or from one that starts with WITH. Save the query as a view, and select from the view.");
            }

            isFirst = false;
        }

        return query;
    }
}
