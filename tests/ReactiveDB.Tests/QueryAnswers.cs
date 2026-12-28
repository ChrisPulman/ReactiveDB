// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Globalization;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Reads query results as text that keeps every digit.</summary>
internal static class QueryAnswers
{
    /// <summary>Runs a query against a new empty database.</summary>
    /// <param name="sql">Query text.</param>
    /// <returns>Cells separated by commas and rows separated by vertical bars.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task<string> ReadAsync(string sql) => ReadAsync(new Database(), sql);

    /// <summary>Runs a query.</summary>
    /// <param name="database">Database to read.</param>
    /// <param name="sql">Query text.</param>
    /// <returns>Cells separated by commas and rows separated by vertical bars.</returns>
    internal static async Task<string> ReadAsync(Database database, string sql) =>
        Format(await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync());

    /// <summary>Runs a query against an open file.</summary>
    /// <param name="database">File to read.</param>
    /// <param name="sql">Query text.</param>
    /// <returns>Cells separated by commas and rows separated by vertical bars.</returns>
    internal static async Task<string> ReadAsync(DatabaseFile database, string sql) =>
        Format(await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync());

    /// <summary>Runs several statements in order.</summary>
    /// <param name="statements">Statements without results.</param>
    /// <returns>Database after the last statement.</returns>
    internal static async Task<Database> CreateAsync(params string[] statements)
    {
        var database = new Database();
        foreach (var statement in statements)
        {
            _ = await database.ExecuteSqlAsync(statement, CancellationToken.None);
        }

        return database;
    }

    /// <summary>Formats rows.</summary>
    /// <param name="rows">Result rows.</param>
    /// <returns>Joined cells.</returns>
    private static string Format(IReadOnlyDictionary<string, object?>[] rows)
    {
        var text = new StringBuilder();
        for (var index = 0; index < rows.Length; index++)
        {
            Append(text.Append(index == 0 ? string.Empty : "|"), rows[index].Values, ',');
        }

        return text.ToString();
    }

    /// <summary>Appends separated values.</summary>
    /// <param name="text">Destination.</param>
    /// <param name="values">Cells or list elements.</param>
    /// <param name="separator">Text between two values.</param>
    private static void Append(StringBuilder text, IEnumerable values, char separator)
    {
        var first = true;
        foreach (var value in values)
        {
            if (!first)
            {
                _ = text.Append(separator);
            }

            first = false;
            if (value is IList items)
            {
                Append(text.Append('['), items, ' ');
                _ = text.Append(']');
            }
            else
            {
                _ = text.Append(Cell(value));
            }
        }
    }

    /// <summary>Formats one value.</summary>
    /// <param name="value">SQL value.</param>
    /// <returns>Invariant text.</returns>
    private static string Cell(object? value) => value switch
    {
        null => "NULL",
        string text => text,
        _ => Convert.ToString(value, CultureInfo.InvariantCulture)!,
    };
}
