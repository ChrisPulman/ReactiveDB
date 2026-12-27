// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Explicit local SQL registration for XLSX worksheets.</summary>
public static partial class ExcelWorkbook
{
    /// <summary>Creates a read_xlsx decoder. Every worksheet row is data; names and types come from the host.</summary>
    /// <param name="columns">SQL declarations in worksheet column order.</param>
    /// <param name="sheetName">Exact worksheet name, or null for the first worksheet.</param>
    /// <returns>A managed SQL reader.</returns>
    /// <exception cref="ArgumentNullException">The columns are null.</exception>
    public static SqlFileReader CreateSqlReader(IReadOnlyDictionary<string, string> columns, string? sheetName)
    {
        ArgumentNullException.ThrowIfNull(columns);
        var names = new string[columns.Count];
        var index = 0;
        foreach (var name in columns.Keys)
        {
            names[index] = name;
            index++;
        }

        return SqlManagedRecords.Create(columns, (context, token) => ReadSqlRecords(context, names, sheetName, token));
    }

    /// <summary>Creates a read_xlsx decoder for the first worksheet.</summary>
    /// <param name="columns">Ordered SQL declarations.</param>
    /// <returns>A managed reader.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static SqlFileReader CreateSqlReader(IReadOnlyDictionary<string, string> columns) => CreateSqlReader(columns, null);

    /// <summary>Maps worksheet cells to explicitly named columns.</summary>
    /// <param name="context">Granted input context.</param>
    /// <param name="names">Expected column names.</param>
    /// <param name="sheetName">Requested worksheet.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Worksheet records.</returns>
    /// <exception cref="FormatException">A row exceeds the declared width.</exception>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadSqlRecords(
        SqlFileReaderContext context,
        string[] names,
        string? sheetName,
        [EnumeratorCancellation] CancellationToken token)
    {
        await using var stream = context.Open();
        await foreach (var row in ReadTypedAsync(stream, sheetName, token).WithCancellation(token).ConfigureAwait(false))
        {
            if (row.Length > names.Length)
            {
                throw new FormatException("XLSX row contains more cells than the declared SQL layout.");
            }

            var record = new Dictionary<string, object?>(names.Length, StringComparer.Ordinal);
            for (var index = 0; index < names.Length; index++)
            {
                record.Add(names[index], index < row.Length ? row[index] : null);
            }

            yield return record;
        }
    }
}
