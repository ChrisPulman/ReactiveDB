// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks collated statements by their rendered results.</summary>
internal static class CollationAssertions
{
    /// <summary>Compares every cell of a result, with commas between cells and semicolons between rows.</summary>
    /// <param name="sql">Statement to execute.</param>
    /// <param name="expected">Rendered rows.</param>
    /// <returns>Assertion completion.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task CheckAsync(string sql, string expected) => CheckAsync(new(), sql, expected);

    /// <summary>Compares every cell of a result over an existing database.</summary>
    /// <param name="database">Queried database.</param>
    /// <param name="sql">Statement to execute.</param>
    /// <param name="expected">Rendered rows.</param>
    /// <returns>Assertion completion.</returns>
    internal static async Task CheckAsync(Database database, string sql, string expected)
    {
        var rows = await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(Render(rows)).IsEqualTo(expected).Because(sql);
    }

    /// <summary>Checks the exception type and the complete diagnostic.</summary>
    /// <param name="sql">Rejected statement.</param>
    /// <param name="message">Exact diagnostic.</param>
    /// <returns>Assertion completion.</returns>
    internal static async Task RejectAsync(string sql, string message)
    {
        var error = await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>().Because(sql);
        await Assert.That(error!.Message).IsEqualTo(message).Because(sql);
    }

    /// <summary>Renders rows in result order.</summary>
    /// <param name="rows">Completed rows.</param>
    /// <returns>Rendered result.</returns>
    internal static string Render(IEnumerable<IReadOnlyDictionary<string, object?>> rows)
    {
        var lines = new List<string>();
        foreach (var row in rows)
        {
            lines.Add(Join(row.Values));
        }

        return string.Join("; ", lines);
    }

    /// <summary>Renders values separated by commas.</summary>
    /// <param name="values">Cells or elements.</param>
    /// <returns>Rendered values.</returns>
    private static string Join(IEnumerable values)
    {
        var parts = new List<string>();
        foreach (var value in values)
        {
            parts.Add(Render(value));
        }

        return string.Join(", ", parts);
    }

    /// <summary>Renders the fields of a struct.</summary>
    /// <param name="fields">Named values.</param>
    /// <returns>Rendered struct.</returns>
    private static string Fields(IReadOnlyDictionary<string, object?> fields)
    {
        var parts = new List<string>();
        foreach (var (name, value) in fields)
        {
            parts.Add($"{name}: {Render(value)}");
        }

        return $"{{{string.Join(", ", parts)}}}";
    }

    /// <summary>Renders one value.</summary>
    /// <param name="value">Result cell.</param>
    /// <returns>Rendered cell.</returns>
    private static string Render(object? value) => value switch
    {
        null => "NULL",
        string text => text,
        IReadOnlyDictionary<string, object?> fields => Fields(fields),
        IEnumerable items => $"[{Join(items)}]",
        _ => Convert.ToString(value, CultureInfo.InvariantCulture)!,
    };
}
