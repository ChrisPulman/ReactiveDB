// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Globalization;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB.Tests;

/// <summary>Formats complete result rows so a criterion can compare values, order and multiplicity at once.</summary>
internal static class SqlCriterionRows
{
    /// <summary>Reads a query from a snapshot.</summary>
    /// <param name="snapshot">Snapshot to query.</param>
    /// <param name="sql">Query.</param>
    /// <returns>Rows separated by semicolons, with cells separated by vertical bars.</returns>
    internal static async Task<string> ReadAsync(DatabaseSnapshot snapshot, string sql) =>
        Format(await snapshot.QuerySql(sql, CancellationToken.None).ToArrayAsync());

    /// <summary>Formats rows in their existing order.</summary>
    /// <param name="rows">Rows.</param>
    /// <returns>Formatted rows.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Format(IEnumerable<Row> rows) => string.Join(';', FormatRows(rows));

    /// <summary>Formats rows whose order the statement does not define.</summary>
    /// <param name="rows">Rows.</param>
    /// <returns>Formatted rows in ordinal order.</returns>
    internal static string FormatUnordered(IEnumerable<Row> rows)
    {
        var lines = FormatRows(rows);
        lines.Sort(StringComparer.Ordinal);
        return string.Join(';', lines);
    }

    /// <summary>Formats each row separately.</summary>
    /// <param name="rows">Rows.</param>
    /// <returns>One line per row.</returns>
    private static List<string> FormatRows(IEnumerable<Row> rows)
    {
        var lines = new List<string>();
        foreach (var row in rows)
        {
            var cells = new List<string>(row.Count);
            foreach (var value in row.Values)
            {
                cells.Add(Cell(value));
            }

            lines.Add(string.Join('|', cells));
        }

        return lines;
    }

    /// <summary>Formats one value without using the current culture.</summary>
    /// <param name="value">Value.</param>
    /// <returns>Text, with NULL for null and brackets around lists.</returns>
    private static string Cell(object? value)
    {
        if (value is null)
        {
            return "NULL";
        }

        if (value is string || value is not IEnumerable items)
        {
            return Convert.ToString(value, CultureInfo.InvariantCulture)!;
        }

        var cells = new List<string>();
        foreach (var item in items)
        {
            cells.Add(Cell(item));
        }

        return $"[{string.Join(',', cells)}]";
    }
}
