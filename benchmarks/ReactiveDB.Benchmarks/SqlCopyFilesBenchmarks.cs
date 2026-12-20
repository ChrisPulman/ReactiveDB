// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares CSV COPY input forms with identical rows and fresh databases.</summary>
[DebuggerDisplay("Rows = {RowCount}")]
[MemoryDiagnoser]
public class SqlCopyFilesBenchmarks
{
    /// <summary>Scratch space for the CSV fixtures.</summary>
    private DirectoryInfo _directory = null!;

    /// <summary>Gets or sets the total rows imported by every input form.</summary>
    [Params(100, 1000)]
    public int RowCount { get; set; }

    /// <summary>Creates one complete input and four equally sized parts.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int fileCount = 4;
        _directory = Directory.CreateTempSubdirectory();
        using var single = new StreamWriter(Path.Combine(_directory.FullName, "single.csv"));
        single.WriteLine("id,value");
        for (var part = 0; part < fileCount; part++)
        {
            using var writer = new StreamWriter(Path.Combine(_directory.FullName, $"part{part}.csv"));
            writer.WriteLine("id,value");
            for (var row = part * RowCount / fileCount; row < (part + 1) * RowCount / fileCount; row++)
            {
                var line = string.Create(CultureInfo.InvariantCulture, $"{row},value");
                single.WriteLine(line);
                writer.WriteLine(line);
            }
        }
    }

    /// <summary>Removes all generated input files.</summary>
    [GlobalCleanup]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Cleanup() => _directory.Delete(true);

    /// <summary>Imports the complete CSV file.</summary>
    /// <returns>The verified transferred row count.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<long> SingleFile() => ImportAsync("'single.csv'");

    /// <summary>Imports four explicitly named CSV files.</summary>
    /// <returns>The verified transferred row count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<long> ExplicitFiles() => ImportAsync("['part0.csv', 'part1.csv', 'part2.csv', 'part3.csv']");

    /// <summary>Imports the same four CSV files through a glob.</summary>
    /// <returns>The verified transferred row count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<long> GlobFiles() => ImportAsync("'part*.csv'");

    /// <summary>Creates independent state and verifies both reported and stored rows.</summary>
    /// <param name="source">SQL source expression.</param>
    /// <returns>The transferred row count.</returns>
    /// <exception cref="InvalidOperationException">The row count does not match the fixture.</exception>
    private async Task<long> ImportAsync(string source)
    {
        var database = new Database { FileTransferRoot = _directory.FullName };
        _ = await database.ExecuteSqlAsync("CREATE TABLE imported (id INTEGER PRIMARY KEY, value VARCHAR)", CancellationToken.None);
        var transferred = await database.ExecuteSqlAsync($"COPY imported FROM {source} (HEADER true)", CancellationToken.None);
        var rows = await database.Current.QuerySql("SELECT count(*) AS n FROM imported", CancellationToken.None).ToArrayAsync();
        if (transferred != RowCount || (long)rows[0]["n"]! != RowCount)
        {
            throw new InvalidOperationException("COPY benchmark imported an unexpected number of rows.");
        }

        return transferred;
    }
}
