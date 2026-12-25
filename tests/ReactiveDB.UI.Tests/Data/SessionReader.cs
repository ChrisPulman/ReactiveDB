// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Tests.Data;

/// <summary>Runs scripts, reads complete results and creates rows from compact text.</summary>
internal static class SessionReader
{
    /// <summary>Text form of a null value.</summary>
    private const string Null = "NULL";

    /// <summary>Runs a script and joins its values.</summary>
    /// <param name="session">Open session.</param>
    /// <param name="sql">Script.</param>
    /// <returns>Rows separated by semicolons and values by vertical bars.</returns>
    internal static async Task<string> TextAsync(IDataSession session, string sql)
    {
        var result = await session.ExecuteAsync(sql, CancellationToken.None);
        return result.Rows is null ? $"affected {result.Affected}" : await TextAsync(result.Rows.Rows);
    }

    /// <summary>Joins the values of every row.</summary>
    /// <param name="source">Rows.</param>
    /// <returns>Rows separated by semicolons and values by vertical bars.</returns>
    internal static async Task<string> TextAsync(IAsyncEnumerable<object?[]> source)
    {
        var rows = new List<string>();
        await foreach (var row in source)
        {
            rows.Add(string.Join('|', Array.ConvertAll(row, static value => value is null ? Null : CellText.Format(value))));
        }

        return string.Join(';', rows);
    }

    /// <summary>Runs a query and returns its first row.</summary>
    /// <param name="session">Open session.</param>
    /// <param name="sql">Query.</param>
    /// <returns>Values in their original types.</returns>
    internal static async Task<object?[]> FirstAsync(IDataSession session, string sql)
    {
        var result = await session.ExecuteAsync(sql, CancellationToken.None);
        return await result.Rows!.Rows.FirstAsync();
    }

    /// <summary>Lists explorer entries.</summary>
    /// <param name="session">Open session.</param>
    /// <param name="parent">Parent entry, or null.</param>
    /// <returns>Entries by name.</returns>
    internal static async Task<OrderedDictionary<string, CatalogItem>> ItemsAsync(IDataSession session, CatalogItem? parent)
    {
        var items = new OrderedDictionary<string, CatalogItem>();
        await foreach (var item in session.BrowseAsync(parent, CancellationToken.None))
        {
            items.Add(item.Name, item);
        }

        return items;
    }

    /// <summary>Creates results from text, recognizing integers, real numbers and NULL.</summary>
    /// <param name="names">Comma-separated column names.</param>
    /// <param name="rows">Rows separated by semicolons and values by vertical bars.</param>
    /// <returns>A single-use result.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static ResultSet Rows(string names, string rows) => Rows(names, Array.ConvertAll(rows.Split(';'), Row));

    /// <summary>Creates results from values.</summary>
    /// <param name="names">Comma-separated column names.</param>
    /// <param name="rows">Row values.</param>
    /// <returns>A single-use result.</returns>
    internal static ResultSet Rows(string names, object?[][] rows)
    {
        var columns = new ColumnNames();
        columns.Set(names.Split(','));
        return new(columns, rows.ToAsyncEnumerable());
    }

    /// <summary>Creates one row from text.</summary>
    /// <param name="text">Values separated by vertical bars.</param>
    /// <returns>The values.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static object?[] Row(string text) => Array.ConvertAll(text.Split('|'), Value);

    /// <summary>Recognizes the type of a value.</summary>
    /// <param name="text">Value text.</param>
    /// <returns>The typed value.</returns>
    private static object? Value(string text)
    {
        if (text is Null)
        {
            return null;
        }

        if (int.TryParse(text, CultureInfo.InvariantCulture, out var integer))
        {
            return integer;
        }

        return double.TryParse(text, CultureInfo.InvariantCulture, out var real) ? real : text;
    }
}
