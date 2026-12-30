// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace ReactiveDB.Paged.Probe;

/// <summary>Validates SQL results and resource accounting with a fresh cache per statement.</summary>
/// <param name="path">Closed column file.</param>
/// <param name="rows">Generated row count.</param>
/// <param name="dataPages">File pages excluding commit slots.</param>
/// <param name="cacheBytes">Page cache capacity.</param>
/// <param name="modulus">Period of generated values.</param>
internal sealed class SqlProbe(string path, int rows, long dataPages, int cacheBytes, int modulus)
{
    /// <summary>Runs two seeks and a grouped full scan.</summary>
    /// <returns>Completion after spill cleanup.</returns>
    internal async Task RunAsync()
    {
        const int half = 2;
        const int take = 5;
        var key = rows - 1L;
        var start = rows / half;
        var spill = Directory.CreateTempSubdirectory("paged-sql-");
        try
        {
            await CheckAsync(spill, "key", $"SELECT id, value FROM app_paged() WHERE id = {key}", key, 1);
            await CheckAsync(spill, "range", $"SELECT id, value FROM app_paged() WHERE id >= {start} AND id <= {key} LIMIT {take}", start, Math.Min(take, rows - start));
            await CheckAsync(spill, "aggregate", "SELECT value, COUNT(*) AS n FROM app_paged() GROUP BY value", 0, Math.Min(rows, modulus));
        }
        finally
        {
            spill.Delete(true);
        }

        await Console.Out.WriteLineAsync("sql-checks=passed");
    }

    /// <summary>Checks a bounded result and its statement log.</summary>
    /// <param name="spill">Isolated spill root.</param>
    /// <param name="operation">Measurement label.</param>
    /// <param name="sql">Statement to run.</param>
    /// <param name="first">First key for a seek.</param>
    /// <param name="expected">Expected result count.</param>
    /// <returns>Completion after closing the file.</returns>
    /// <exception cref="InvalidDataException">The measured result or resource use violates the probe limits.</exception>
    private async Task CheckAsync(DirectoryInfo spill, string operation, string sql, long first, int expected)
    {
        const int statementBytes = 1 << 20;
        const int columns = 2;
        const int seekAllowance = 2;
        var aggregate = operation == "aggregate";
        var budget = new MemoryBudget(statementBytes + cacheBytes, statementBytes);
        await using var file = await PagedDatabase.OpenAsync(path, columns, cacheBytes, budget, CancellationToken.None);
        var table = file.Current.AsTable("app_paged", "id", "value");
        var engine = new Database([], [new ApplicationTableExtension("paged", "1.0.0", [table])]) { MemoryBudget = budget };
        _ = await engine.ExecuteSqlAsync("LOAD paged", default);
        var directory = spill.FullName.Replace("'", "''", StringComparison.Ordinal);
        _ = await engine.ExecuteSqlAsync($"SET query_spill_directory = '{directory}'", default);
        _ = await engine.ExecuteSqlAsync("SET query_spill_bytes = '2GiB'", default);
        _ = await engine.ExecuteSqlAsync("SET enable_logging=true", default);
        var watch = Stopwatch.GetTimestamp();
        var (count, total) = await ReadAsync(engine, sql, first, expected, aggregate);
        var limit = long.Log2(dataPages) + seekAllowance;
        if (count != expected || (aggregate ? total != rows || file.Misses != dataPages : file.Misses < 1 || file.Misses > limit))
        {
            throw new InvalidDataException($"Unexpected SQL {operation} rows={count} pages={file.Misses}.");
        }

        var resident = file.ResidentBytes;
        var pages = file.Misses;
        var entry = await engine.Current.QuerySql("SELECT * FROM reactivedb_logs()", default).SingleAsync();
        var peak = (long)entry["peak_buffered_bytes"]!;
        var written = (long)entry["spill_bytes"]!;
        if (peak > statementBytes || (aggregate && Math.Min(peak, written) <= 0))
        {
            throw new InvalidDataException($"SQL {operation} peak={peak} spill={written}.");
        }

        await CheckReleaseAsync(file, spill, budget, statementBytes);
        using var process = Process.GetCurrentProcess();
        var result = aggregate ? $"groups={count} total={total}" : $"first={first} last={first + count - 1} rows={count}";
        await Console.Out.WriteLineAsync($"sql={operation} {result} pages={pages} peakBufferedBytes={peak} spillBytes={written} "
            + $"peakReservedBytes={budget.PeakBytes} remainingBytes={budget.UsedBytes} spillFilesRemaining=0 "
            + $"residentBytes={resident} peakWorkingSetBytes={process.PeakWorkingSet64} milliseconds={Stopwatch.GetElapsedTime(watch).TotalMilliseconds:F2}");
    }

    /// <summary>Checks statement and cache release separately.</summary>
    /// <param name="file">Open file.</param>
    /// <param name="spill">Spill root.</param>
    /// <param name="budget">Shared account.</param>
    /// <param name="statementBytes">Statement lease.</param>
    /// <returns>Completion after close.</returns>
    /// <exception cref="InvalidDataException">The measured result or resource use violates the probe limits.</exception>
    private async Task CheckReleaseAsync(PagedDatabase file, DirectoryInfo spill, MemoryBudget budget, int statementBytes)
    {
        if (file.ResidentBytes > cacheBytes || spill.GetFileSystemInfos().Length != 0 || budget.PeakBytes < statementBytes
            || budget.PeakBytes > budget.TotalBytes || budget.UsedBytes != file.ResidentBytes)
        {
            throw new InvalidDataException("SQL statement or cache resource checks failed.");
        }

        await file.DisposeAsync();
        if (budget.UsedBytes != 0 || budget.WaitingStatements != 0)
        {
            throw new InvalidDataException("SQL reservations remain after close.");
        }
    }

    /// <summary>Streams the result and checks every key or group.</summary>
    /// <param name="engine">SQL engine.</param>
    /// <param name="sql">Statement.</param>
    /// <param name="first">First key.</param>
    /// <param name="expected">Expected result size.</param>
    /// <param name="aggregate">Whether to validate groups.</param>
    /// <returns>Result size and sum of group counts.</returns>
    /// <exception cref="InvalidDataException">The measured result or resource use violates the probe limits.</exception>
    private async Task<(int Count, long Total)> ReadAsync(Database engine, string sql, long first, int expected, bool aggregate)
    {
        var seen = new bool[modulus];
        var count = 0;
        long total = 0;
        await foreach (var row in engine.Current.QuerySql(sql, default))
        {
            var value = (long)row["value"]!;
            if (aggregate)
            {
                var n = (long)row["n"]!;
                if (value < 0 || value >= expected || seen[value] || n != GroupSize(value))
                {
                    throw new InvalidDataException("Incorrect SQL group.");
                }

                seen[value] = true;
                total += n;
            }
            else if ((long)row["id"]! != first + count || value != (first + count) % modulus)
            {
                throw new InvalidDataException("Incorrect SQL key or value.");
            }

            count++;
        }

        return (count, total);
    }

    /// <summary>Counts full periods and the final partial period.</summary>
    /// <param name="value">Group key.</param>
    /// <returns>Expected count.</returns>
    private long GroupSize(long value) => (rows / modulus) + (value < rows % modulus ? 1 : 0);
}
