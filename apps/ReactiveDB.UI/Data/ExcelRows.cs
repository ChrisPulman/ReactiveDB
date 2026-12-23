// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.UI.Data;

/// <summary>Reads a worksheet as named rows.</summary>
internal static class ExcelRows
{
    /// <summary>Uses a first row of text as column names, or generates names when it holds data.</summary>
    /// <param name="path">Workbook path.</param>
    /// <param name="sheet">Exact worksheet name.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Named rows.</returns>
    internal static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadAsync(
        string path,
        string sheet,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var stream = TableFiles.OpenShared(path);
        string[]? names = null;
        await foreach (var row in ExcelWorkbook.ReadAsync(stream, sheet, cancellationToken).ConfigureAwait(false))
        {
            if (names is null && Array.TrueForAll(row, static value => value is string { Length: > 0 }))
            {
                names = SqlName.SimpleAll(Array.ConvertAll(row, static value => (string)value!));
                continue;
            }

            names = Extend(names ?? [], row.Length);
            var values = new Dictionary<string, object?>(row.Length, StringComparer.OrdinalIgnoreCase);
            for (var index = 0; index < row.Length; index++)
            {
                values.Add(names[index], row[index]);
            }

            yield return values;
        }
    }

    /// <summary>Adds generated names for cells to the right of the header.</summary>
    /// <param name="names">Known names.</param>
    /// <param name="width">Required count.</param>
    /// <returns>At least the required number of distinct names.</returns>
    private static string[] Extend(string[] names, int width)
    {
        if (names.Length >= width)
        {
            return names;
        }

        var extended = new string[width];
        for (var index = 0; index < width; index++)
        {
            extended[index] = index < names.Length ? names[index] : $"column{index + 1}";
        }

        return SqlName.SimpleAll(extended);
    }
}
