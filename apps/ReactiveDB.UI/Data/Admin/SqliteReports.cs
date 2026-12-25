// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Platform;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Admin;

/// <summary>Reads what a single query cannot tell about a SQLite file.</summary>
internal static class SqliteReports
{
    /// <summary>Title of the filtered column.</summary>
    internal const string Filter = "Filter by";

    /// <summary>Title of the answer whether an index is used.</summary>
    internal const string UsesIndex = "Uses an index";

    /// <summary>Extension of the write-ahead log.</summary>
    private const string LogExtension = "-wal";

    /// <summary>Main database of a connection.</summary>
    private const string Main = "main";

    /// <summary>Size of a write-ahead log that is worth merging.</summary>
    private const long LargeLog = 64L * 1024 * 1024;

    /// <summary>Most problems that a check lists.</summary>
    private const int MaximumProblems = 100;

    /// <summary>Position of the table that a broken row refers to.</summary>
    private const int ParentPosition = 2;

    /// <summary>Counts the rows of every table.</summary>
    /// <param name="session">Source.</param>
    /// <param name="cancellationToken">Stops the queries.</param>
    /// <returns>Tables, the largest first.</returns>
    internal static async Task<AdminTable> TablesAsync(ProviderSession session, CancellationToken cancellationToken)
    {
        var tables = await SqliteQueries.All.Tables.ReadAsync(session, cancellationToken).ConfigureAwait(false);
        var counts = new object?[tables.Rows.Length];
        for (var index = 0; index < counts.Length; index++)
        {
            var item = new CatalogItem(CatalogKind.Table, tables.Row(index).Text(AdminNames.Table));
            await foreach (var row in session.RowsAsync($"SELECT count(*) FROM {session.Dialect.Relation(item)}", null, cancellationToken).ConfigureAwait(false))
            {
                counts[index] = row[0];
            }
        }

        var counted = tables.Insert(1, new(AdminNames.Rows), counts);
        Array.Sort(counted.Rows, static (left, right) => AdminText.Compare(right[1], left[1]));
        return counted;
    }

    /// <summary>Reads how the file is divided.</summary>
    /// <param name="session">Source.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>Facts.</returns>
    internal static async Task<List<AdminFact>> StorageAsync(ProviderSession session, CancellationToken cancellationToken)
    {
        var facts = new List<AdminFact>();
        await foreach (var row in SqliteLive.StorageAsync(session.Database, Main, cancellationToken).ConfigureAwait(false))
        {
            var size = Convert.ToInt64(row["page_size"], System.Globalization.CultureInfo.InvariantCulture);
            var pages = Convert.ToInt64(row["page_count"], System.Globalization.CultureInfo.InvariantCulture);
            var free = Convert.ToInt64(row["free_pages"], System.Globalization.CultureInfo.InvariantCulture);
            facts.AddRange(
            [
                new("Database size", StatusText.Size(size * pages)),
                new("Unused inside the file", StatusText.Size(size * free), "Space of deleted rows. New rows use it first."),
                new("Write-ahead log", StatusText.Size(LogSize(session.Location)), "Changes that are not yet merged into the file."),
                new("Pages", $"{pages:N0} of {StatusText.Size(size)}"),
                new("Table version", $"{row["user_version"]:N0}", "Number that applications store as user_version."),
            ]);
        }

        return facts;
    }

    /// <summary>Judges the write-ahead log.</summary>
    /// <param name="log">Size of the log.</param>
    /// <returns>A remark, or null when it is small.</returns>
    internal static AdminFinding? CheckLog(long log) => log < LargeLog
        ? null
        : new(FindingLevel.Note, "The write-ahead log is long", $"It holds {StatusText.Size(log)}. Merge it into the file to make reading faster.") { Command = HealthRules.MaintainCommand };

    /// <summary>Measures the write-ahead log.</summary>
    /// <param name="path">Database file.</param>
    /// <returns>The size, zero when there is none.</returns>
    internal static long LogSize(string path)
    {
        var log = new FileInfo($"{path}{LogExtension}");
        return log.Exists ? log.Length : 0;
    }

    /// <summary>Asks SQLite how it would find rows by each column of a table.</summary>
    /// <param name="session">Source.</param>
    /// <param name="table">Table.</param>
    /// <param name="cancellationToken">Stops the queries.</param>
    /// <returns>One row for each column.</returns>
    internal static async Task<AdminTable> PlansAsync(ProviderSession session, string table, CancellationToken cancellationToken)
    {
        var columns = new List<string>();
        var values = new Dictionary<string, object?> { ["@table"] = table };
        await foreach (var row in session.RowsAsync("SELECT name FROM pragma_table_info(@table) ORDER BY cid", values, cancellationToken).ConfigureAwait(false))
        {
            columns.Add(CellText.Format(row[0]));
        }

        var plans = new List<object?[]>(columns.Count);
        foreach (var column in columns)
        {
            var scan = new RelationalScan { Filters = [new(column, RelationalComparison.Equal, 0)] };
            var lines = new List<string>();
            await foreach (var row in SqliteLive.ExplainScanAsync(session.Database, table, Main, scan, cancellationToken).ConfigureAwait(false))
            {
                lines.Add(CellText.Format(row["detail"]));
            }

            var plan = string.Join("; ", lines);
            plans.Add([column, plan.Contains("SEARCH", StringComparison.Ordinal), plan]);
        }

        return new([new(Filter), new(UsesIndex, AdminFormat.YesNo), new("Plan of SQLite")], [.. plans]);
    }

    /// <summary>Checks the structure of the file, its indexes and its foreign keys.</summary>
    /// <param name="session">Source.</param>
    /// <param name="progress">Receives the present step.</param>
    /// <param name="cancellationToken">Stops the check.</param>
    /// <returns>Problems, empty when nothing is wrong.</returns>
    internal static async Task<List<string>> CheckAsync(ProviderSession session, IProgress<string> progress, CancellationToken cancellationToken)
    {
        var problems = await CheckPagesAsync(session, progress, cancellationToken).ConfigureAwait(false);
        problems.AddRange(await CheckReferencesAsync(session, progress, cancellationToken).ConfigureAwait(false));
        return problems;
    }

    /// <summary>Writes a consistent copy while the file stays in use.</summary>
    /// <param name="session">Source.</param>
    /// <param name="path">New file.</param>
    /// <param name="isChecked">Whether to read the copy again.</param>
    /// <param name="progress">Receives the present step.</param>
    /// <param name="cancellationToken">Stops the copy.</param>
    /// <returns>Rows without a matching row, which the original has as well. The copy is useful in spite of them.</returns>
    /// <exception cref="InvalidDataException">The copy has errors.</exception>
    internal static async Task<List<string>> BackUpAsync(ProviderSession session, string path, bool isChecked, IProgress<string> progress, CancellationToken cancellationToken)
    {
        var partial = BackupFiles.PartialOf(path);
        List<string> references = [];
        try
        {
            progress.Report("Writing the copy…");

            // SQLite fills an empty file, which has the rights of the original.
            await AtomicFile.CreateLike(partial, session.Location).DisposeAsync().ConfigureAwait(false);
            _ = await ReadAsync(session, $"VACUUM INTO {session.Dialect.Literal(partial)}", cancellationToken).ConfigureAwait(false);
            if (isChecked)
            {
                await using var copy = (ProviderSession)await SourceFactory.OpenSqliteAsync(partial, false, true, cancellationToken).ConfigureAwait(false);
                var problems = await CheckPagesAsync(copy, progress, cancellationToken).ConfigureAwait(false);
                if (problems.Count != 0)
                {
                    throw new InvalidDataException($"The copy has errors, and so has the original: {string.Join("; ", problems)}");
                }

                references = await CheckReferencesAsync(copy, progress, cancellationToken).ConfigureAwait(false);
            }

            cancellationToken.ThrowIfCancellationRequested();
            File.Move(partial, path);
            return references;
        }
        finally
        {
            File.Delete(partial);
        }
    }

    /// <summary>Checks the pages of a file and its indexes.</summary>
    /// <param name="session">Source.</param>
    /// <param name="progress">Receives the present step.</param>
    /// <param name="cancellationToken">Stops the check.</param>
    /// <returns>Problems, empty when nothing is wrong.</returns>
    private static async Task<List<string>> CheckPagesAsync(ProviderSession session, IProgress<string> progress, CancellationToken cancellationToken)
    {
        progress.Report("Checking pages and indexes…");
        var messages = await ReadAsync(session, $"PRAGMA {Main}.integrity_check({MaximumProblems})", cancellationToken).ConfigureAwait(false);
        return messages is ["ok"] ? [] : messages;
    }

    /// <summary>Runs a statement that reads the whole file. A source stops its own statements at once, which the functions of the provider cannot.</summary>
    /// <param name="session">Source.</param>
    /// <param name="sql">Statement.</param>
    /// <param name="cancellationToken">Stops the statement.</param>
    /// <returns>First value of each row.</returns>
    private static async Task<List<string>> ReadAsync(ProviderSession session, string sql, CancellationToken cancellationToken)
    {
        var values = new List<string>();
        await foreach (var row in session.RowsAsync(sql, null, cancellationToken).ConfigureAwait(false))
        {
            values.Add(CellText.Format(row[0]));
        }

        return values;
    }

    /// <summary>Finds rows that refer to a missing row.</summary>
    /// <param name="session">Source.</param>
    /// <param name="progress">Receives the present step.</param>
    /// <param name="cancellationToken">Stops the check.</param>
    /// <returns>One sentence for each pair of tables, empty when nothing is wrong.</returns>
    private static async Task<List<string>> CheckReferencesAsync(ProviderSession session, IProgress<string> progress, CancellationToken cancellationToken)
    {
        var problems = new List<string>();
        progress.Report("Checking foreign keys…");
        const string sql = "SELECT \"table\", min(rowid), parent, count(*) FROM pragma_foreign_key_check() GROUP BY \"table\", parent";
        await foreach (var row in session.RowsAsync(sql, null, cancellationToken).ConfigureAwait(false))
        {
            var rows = StatusText.Rows((long)(AdminText.Number(row[^1]) ?? 0));
            var (table, parent) = (CellText.Format(row[0]), CellText.Format(row[ParentPosition]));

            // Rows of a table without row identity have no number that could be named.
            var example = row[1] is { } number ? $", for example row {CellText.Format(number)}" : string.Empty;
            problems.Add($"{rows} of table {table} without a matching row in {parent}{example}");
        }

        return problems;
    }
}
