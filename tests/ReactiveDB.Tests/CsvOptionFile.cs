// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Reads one CSV file with the options under test and formats the rows for comparison.</summary>
internal static class CsvOptionFile
{
    /// <summary>File name in the granted directory.</summary>
    internal const string Name = "data.csv";

    /// <summary>Reads every column of a new file.</summary>
    /// <param name="content">File text.</param>
    /// <param name="options">Reader options after the path.</param>
    /// <returns>Rows separated by a vertical bar.</returns>
    internal static async Task<string> ReadAsync(string content, string options)
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(Name), content);
        return await QueryAsync(root, $"SELECT * FROM read_csv('{Name}', {options})");
    }

    /// <summary>Runs a file query and formats its rows.</summary>
    /// <param name="root">Granted directory.</param>
    /// <param name="sql">File query.</param>
    /// <returns>Rows separated by a vertical bar.</returns>
    internal static async Task<string> QueryAsync(TransferRoot root, string sql)
    {
        var rows = new List<string>();
        await foreach (var row in root.Database.QueryFilesSqlAsync(sql, CancellationToken.None))
        {
            var cells = new List<string>();
            foreach (var (name, value) in row)
            {
                cells.Add($"{name}={Format(value)}");
            }

            rows.Add(string.Join(';', cells));
        }

        return string.Join('|', rows);
    }

    /// <summary>Formats a value with its type, except for text and null.</summary>
    /// <param name="value">Cell value.</param>
    /// <returns>Invariant text.</returns>
    private static string Format(object? value) => value switch
    {
        null => "null",
        string text => $"'{text}'",
        DateOnly date => string.Create(CultureInfo.InvariantCulture, $"DateOnly:{date:yyyy-MM-dd}"),
        DateTime time => string.Create(CultureInfo.InvariantCulture, $"DateTime:{time:yyyy-MM-ddTHH:mm:ss}"),
        DateTimeOffset time => string.Create(CultureInfo.InvariantCulture, $"DateTimeOffset:{time:yyyy-MM-ddTHH:mm:sszzz}"),
        _ => string.Create(CultureInfo.InvariantCulture, $"{value.GetType().Name}:{value}"),
    };
}
