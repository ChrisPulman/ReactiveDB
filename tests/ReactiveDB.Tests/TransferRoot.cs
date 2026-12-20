// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Owns a temporary file transfer root and a database granted access to it.</summary>
internal sealed class TransferRoot : IDisposable
{
    /// <summary>Temporary directory.</summary>
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory();

    /// <summary>Initializes a new instance of the <see cref="TransferRoot"/> class.</summary>
    internal TransferRoot() => Database = Create();

    /// <summary>Gets the granted database.</summary>
    internal Database Database { get; }

    /// <summary>Gets the root directory.</summary>
    internal string Path => _directory.FullName;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _directory.Delete(true);

    /// <summary>Formats rows with CLR type names and invariant values.</summary>
    /// <param name="snapshot">Catalog.</param>
    /// <param name="sql">Query.</param>
    /// <returns>One line per row.</returns>
    internal static async Task<string[]> RowsAsync(DatabaseSnapshot snapshot, string sql)
    {
        var rows = await snapshot.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        var lines = new string[rows.Length];
        for (var index = 0; index < rows.Length; index++)
        {
            var line = new StringBuilder();
            foreach (var pair in rows[index])
            {
                _ = line.Append(pair.Key).Append('=').Append(Describe(pair.Value)).Append(';');
            }

            lines[index] = line.ToString();
        }

        return lines;
    }

    /// <summary>Creates another database granted the same root.</summary>
    /// <returns>An empty database.</returns>
    internal Database Create() => new() { FileTransferRoot = Path };

    /// <summary>Combines a relative name with the root.</summary>
    /// <param name="name">Relative name.</param>
    /// <returns>Full path.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string Combine(string name) => System.IO.Path.Combine(Path, name);

    /// <summary>Executes one statement against the granted database.</summary>
    /// <param name="sql">Statement.</param>
    /// <returns>Affected or transferred rows.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal ValueTask<long> ExecuteAsync(string sql) => Database.ExecuteSqlAsync(sql, CancellationToken.None);

    /// <summary>Describes one value with its type.</summary>
    /// <param name="value">Value.</param>
    /// <returns>Type and invariant text.</returns>
    private static string Describe(object? value) => value switch
    {
        null => "null",
        DateTime time => $"DateTime:{time.ToString("O", CultureInfo.InvariantCulture)}",
        IFormattable formattable => $"{value.GetType().Name}:{formattable.ToString(null, CultureInfo.InvariantCulture)}",
        _ => $"{value.GetType().Name}:{value}",
    };
}
