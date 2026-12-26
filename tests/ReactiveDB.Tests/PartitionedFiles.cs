// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Owns five partitioned files, a table with the same rows, and a way to deny access to single files.</summary>
internal sealed class PartitionedFiles : IDisposable
{
    /// <summary>Reader call with typed partitions.</summary>
    internal const string Reader = "read_csv('sales/**/*.csv', header=true, hive_partitioning=true, hive_types={'year':'INTEGER'})";

    /// <summary>All files in scan order.</summary>
    internal const string All = "2025e 2025w 2026e 2026w nulle";

    /// <summary>Partition values, identifiers and amounts of each file.</summary>
    private static readonly (string Name, string Region, string Year, (int Id, int Amount)[] Rows)[] Content =
    [
        ("2025e", "east", "2025", [(1, 10), (2, 40)]),
        ("2025w", "west", "2025", [(3, 10)]),
        ("2026e", "east", "2026", [(4, 40), (5, 10)]),
        ("2026w", "west", "2026", [(6, 70)]),
        ("nulle", "east", "NULL", [(7, 10)]),
    ];

    /// <summary>Granted directory.</summary>
    private readonly TransferRoot _root = new();

    /// <summary>Full path by short name.</summary>
    private readonly SortedDictionary<string, string> _files = new(StringComparer.Ordinal);

    /// <summary>Gets the granted database.</summary>
    internal Database Database => _root.Database;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _root.Dispose();

    /// <summary>Writes the files and the reference tables.</summary>
    /// <returns>Prepared fixture.</returns>
    internal static async Task<PartitionedFiles> CreateAsync()
    {
        var result = new PartitionedFiles();
        await result.Execute("CREATE TABLE t(id BIGINT PRIMARY KEY, amount BIGINT, region VARCHAR, year INTEGER)");
        await result.Execute("CREATE TABLE d(id BIGINT PRIMARY KEY, name VARCHAR, year INTEGER)");
        await result.Execute("INSERT INTO d VALUES (1, 'one', 2026), (4, 'four', 2026), (6, 'six', 2025), (9, 'nine', 2025)");
        foreach (var (name, region, year, rows) in Content)
        {
            var text = new StringBuilder("id,amount\n");
            foreach (var (id, amount) in rows)
            {
                _ = text.Append(CultureInfo.InvariantCulture, $"{id},{amount}\n");
                await result.Execute(string.Create(CultureInfo.InvariantCulture, $"INSERT INTO t VALUES ({id}, {amount}, '{region}', {year})"));
            }

            var partition = year == "NULL" ? "__HIVE_DEFAULT_PARTITION__" : year;
            result._files.Add(name, await result.WriteAsync($"sales/region={region}/year={partition}/data.csv", text.ToString()));
        }

        return result;
    }

    /// <summary>Denies every other open of a file until disposal.</summary>
    /// <param name="path">Full path.</param>
    /// <returns>Exclusive handle.</returns>
    internal static FileStream Deny(string path) => new(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

    /// <summary>Writes one file below the granted directory.</summary>
    /// <param name="relative">Relative name with forward slashes.</param>
    /// <param name="text">Content.</param>
    /// <returns>Full path.</returns>
    internal async Task<string> WriteAsync(string relative, string text)
    {
        var path = PathOf(relative);
        await File.WriteAllTextAsync(path, text);
        return path;
    }

    /// <summary>Creates the directory of a file.</summary>
    /// <param name="relative">Relative name with forward slashes.</param>
    /// <returns>Full path.</returns>
    internal string PathOf(string relative)
    {
        var path = _root.Combine(relative.Replace('/', Path.DirectorySeparatorChar));
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return path;
    }

    /// <summary>Denies one file at a time to find every file that a query opens.</summary>
    /// <param name="sql">File query.</param>
    /// <returns>Short names of the opened files.</returns>
    internal async Task<string> OpenedAsync(string sql)
    {
        var opened = new List<string>();
        foreach (var (name, path) in _files)
        {
            await using var denied = Deny(path);
            try
            {
                _ = await QueryAsync(sql);
            }
            catch (IOException)
            {
                opened.Add(name);
            }
        }

        return string.Join(' ', opened);
    }

    /// <summary>Runs a file query.</summary>
    /// <param name="sql">File query.</param>
    /// <returns>Rendered rows.</returns>
    internal async Task<string[]> QueryAsync(string sql) => Render(await Database.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync());

    /// <summary>Runs the same query on the reference table, which never skips rows.</summary>
    /// <param name="sql">Table query.</param>
    /// <returns>Rendered rows.</returns>
    internal async Task<string[]> TableAsync(string sql) => Render(await Database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync());

    /// <summary>Executes one statement.</summary>
    /// <param name="sql">Statement.</param>
    /// <returns>Completion.</returns>
    internal async Task Execute(string sql) => _ = await _root.ExecuteAsync(sql);

    /// <summary>Renders names and values.</summary>
    /// <param name="rows">Result rows.</param>
    /// <returns>One text for each row.</returns>
    private static string[] Render(IReadOnlyDictionary<string, object?>[] rows)
    {
        var lines = new string[rows.Length];
        for (var index = 0; index < rows.Length; index++)
        {
            var cells = new List<string>();
            foreach (var (name, value) in rows[index])
            {
                cells.Add(string.Create(CultureInfo.InvariantCulture, $"{name}={value ?? "null"}"));
            }

            lines[index] = string.Join(';', cells);
        }

        return lines;
    }
}
