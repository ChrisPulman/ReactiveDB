// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Admin;

/// <summary>Collects facts and problems of a ReactiveDB database.</summary>
internal static class NativeHealth
{
    /// <summary>List of tables.</summary>
    internal const string TablesReport = "tables";

    /// <summary>List of superfluous indexes.</summary>
    internal const string IndexReport = "index-advice";

    /// <summary>List of snapshots.</summary>
    internal const string SnapshotReport = "snapshots";

    /// <summary>Command that merges the change log.</summary>
    internal const string MergeCommand = "merge-log";

    /// <summary>Command that writes an in-memory database to a file.</summary>
    internal const string SaveCommand = "save-memory";

    /// <summary>Largest file, change or backup that ReactiveDB can read, because each is one array in memory.</summary>
    internal static readonly long SizeLimit = Array.MaxLength;

    /// <summary>Share of the limit that needs attention now.</summary>
    private const double DangerShare = 0.9;

    /// <summary>Share of the limit that needs planning.</summary>
    private const double WarningShare = 0.5;

    /// <summary>Number of commits after which opening the file becomes slow.</summary>
    private const int ManySegments = 1_000;

    /// <summary>Size of a change log that is worth merging.</summary>
    private const long LargeLog = 16L * 1024 * 1024;

    /// <summary>Converts a share to percent.</summary>
    private const double Percent = 100;

    /// <summary>Most names listed in a remark.</summary>
    private const int MaximumNames = 5;

    /// <summary>Reads the sizes of a database.</summary>
    /// <param name="session">Source.</param>
    /// <param name="cancellationToken">Stops the queries.</param>
    /// <returns>Facts.</returns>
    internal static async Task<List<AdminFact>> SizeAsync(NativeSession session, CancellationToken cancellationToken)
    {
        var facts = new List<AdminFact>();
        if (session.Store.Path is { } path)
        {
            var (file, log, segments) = Measure(path);
            var share = Share(file, log);
            var format = await NativeMaintenance.FormatAsync(session.Store, cancellationToken).ConfigureAwait(false);
            facts.Add(new("Database file", file == 0 ? "Not written yet" : StatusText.Size(file), "Size of the file after the last merge of the change log."));
            var commits = segments == 0 ? "Empty" : $"{StatusText.Size(log)} in {StatusText.Count(segments, "commit")}";
            facts.Add(new("Change log", commits, "Commits since the last merge. They are stored beside the file."));
            const string help = "A database file and each change must stay below 2 GiB, because ReactiveDB reads each of them at once.";
            facts.Add(new("Used of the 2 GiB limit", AdminText.Format(share * Percent, AdminFormat.Percent), help) { Share = share });
            facts.Add(new("File format", FormatName(format), "Maintenance keeps the format. 'Convert the file format' changes it."));
        }
        else
        {
            facts.Add(new("Storage", "In memory only", "Everything is lost when the database is closed."));
        }

        facts.Add(new(
            "Memory of this application",
            StatusText.Size(Environment.WorkingSet),
            "ReactiveDB keeps the whole database in memory. The number includes every open source and the interface."));
        facts.Add(new(AdminNames.Version, $"{session.Snapshot.Version:N0}", "Every commit increases the version by one."));
        return facts;
    }

    /// <summary>Counts what a database contains.</summary>
    /// <param name="session">Source.</param>
    /// <param name="cancellationToken">Stops the queries.</param>
    /// <returns>Facts.</returns>
    internal static async Task<List<AdminFact>> ContentsAsync(NativeSession session, CancellationToken cancellationToken)
    {
        var snapshot = session.Snapshot;
        var tables = await NativeQueries.Tables.ReadAsync(snapshot, cancellationToken).ConfigureAwait(false);
        long rows = 0;
        long indexes = 0;
        for (var index = 0; index < tables.Rows.Length; index++)
        {
            var row = tables.Row(index);
            rows += row.Whole(AdminNames.Rows) ?? 0;
            indexes += row.Whole(NativeQueries.IndexCount) ?? 0;
        }

        return
        [
            new("Tables", $"{tables.Rows.Length:N0}"),
            new(AdminNames.Rows, $"{rows:N0}"),
            new(NativeQueries.IndexCount, $"{indexes:N0}"),
            .. AdminFact.From(await NativeQueries.Views.ReadAsync(snapshot, cancellationToken).ConfigureAwait(false)),
            .. AdminFact.From(await NativeQueries.Sequences.ReadAsync(snapshot, cancellationToken).ConfigureAwait(false)),
            new("Attached databases", $"{session.Attachments.Items.Count:N0}"),
        ];
    }

    /// <summary>Looks for problems.</summary>
    /// <param name="session">Source.</param>
    /// <param name="cancellationToken">Stops the queries.</param>
    /// <returns>Remarks, the most important first.</returns>
    internal static async Task<List<AdminFinding>> CheckAsync(NativeSession session, CancellationToken cancellationToken)
    {
        var findings = new List<AdminFinding>();
        if (session.Store.Path is { } path)
        {
            var (file, log, segments) = Measure(path);
            if (CheckSize(file, log) is { } size)
            {
                findings.Add(size);
            }

            if (CheckLog(file, log, segments) is { } merge)
            {
                findings.Add(merge);
            }
        }
        else
        {
            findings.Add(new(FindingLevel.Warning, "Only in memory", "The tables are lost when this database is closed. Save it to a file to keep them.") { Command = SaveCommand });
        }

        CheckState(session, findings);
        var snapshot = session.Snapshot;
        CheckKeys(await NativeQueries.Tables.ReadAsync(snapshot, cancellationToken).ConfigureAwait(false), findings);
        var indexes = await NativeReports.IndexAdviceAsync(snapshot, cancellationToken).ConfigureAwait(false);
        if (indexes.Rows.Length != 0)
        {
            findings.Add(IndexFinding(indexes.Rows.Length));
        }

        findings.Sort(static (left, right) => right.Level.CompareTo(left.Level));
        return findings;
    }

    /// <summary>Judges the size of a database against the limit.</summary>
    /// <param name="file">Size of the file.</param>
    /// <param name="log">Size of the change log.</param>
    /// <returns>A remark, or null when there is enough space.</returns>
    internal static AdminFinding? CheckSize(long file, long log) => Share(file, log) switch
    {
        >= DangerShare and var share => new(
            FindingLevel.Danger,
            "The database has almost reached its size limit",
            $"It uses {share * Percent:N0}% of 2 GiB. When the file grows beyond the limit, ReactiveDB can neither merge, back up nor open it. Move old rows to another database now."),
        >= WarningShare and var share => new(
            FindingLevel.Warning,
            "The database is growing towards its size limit",
            $"It uses {share * Percent:N0}% of the 2 GiB that a ReactiveDB file can hold. Plan to move old rows to another database.") { Report = TablesReport },
        _ => null,
    };

    /// <summary>Judges the change log.</summary>
    /// <param name="file">Size of the file.</param>
    /// <param name="log">Size of the change log.</param>
    /// <param name="segments">Number of commits in the log.</param>
    /// <returns>A remark, or null when the log is short.</returns>
    internal static AdminFinding? CheckLog(long file, long log, int segments) =>
        segments >= ManySegments || (log >= LargeLog && log > file)
            ? new(
                FindingLevel.Warning,
                "The change log is long",
                $"It holds {StatusText.Count(segments, "commit")} with {StatusText.Size(log)}. Merge it so that the database opens faster. "
                + "Earlier versions can no longer be restored after that.") { Command = MergeCommand }
            : null;

    /// <summary>Creates the remark about superfluous indexes, which every engine shares.</summary>
    /// <param name="count">Number of indexes.</param>
    /// <returns>The remark.</returns>
    internal static AdminFinding IndexFinding(int count) => new(
        FindingLevel.Note,
        count == 1 ? "1 superfluous index" : $"{count:N0} superfluous indexes",
        "Another index already covers the same columns. Removing one makes changes faster.") { Report = IndexReport };

    /// <summary>Names a file format for people.</summary>
    /// <param name="format">Format.</param>
    /// <returns>The name.</returns>
    internal static string FormatName(CheckpointFormat format) => format switch
    {
        CheckpointFormat.Paged => "Paged (4 KiB)",
        CheckpointFormat.Incremental => "Incremental (16 KiB)",
        _ => "Compact",
    };

    /// <summary>Calculates the used share of the size limit.</summary>
    /// <param name="file">Size of the file.</param>
    /// <param name="log">Size of the change log, which a merge adds to the file.</param>
    /// <returns>The share, where one is the limit.</returns>
    private static double Share(long file, long log) => (double)(file + log) / SizeLimit;

    /// <summary>Measures the files of a database.</summary>
    /// <param name="path">Database file.</param>
    /// <returns>Size of the file, size of the change log and number of commits in it.</returns>
    private static (long File, long Log, int Segments) Measure(string path)
    {
        var info = new FileInfo(path);
        var (log, segments) = DatabaseFiles.Measure(path);
        return (info.Exists ? info.Length : 0, log, segments);
    }

    /// <summary>Looks at transactions and snapshots.</summary>
    /// <param name="session">Source.</param>
    /// <param name="findings">Receives remarks.</param>
    private static void CheckState(NativeSession session, List<AdminFinding> findings)
    {
        if (session.Store.Writer.Open is not null)
        {
            findings.Add(new(FindingLevel.Warning, "A transaction is open", "Other changes wait until it is ended with COMMIT or ROLLBACK in the editor that started it."));
        }

        if (session.IsReadOnly)
        {
            findings.Add(new(FindingLevel.Note, "Opened for reading only", "Changes are refused until the database is opened again without this restriction."));
        }

        var pins = session.Pins.Items.Count;
        if (pins != 0)
        {
            findings.Add(new(
                FindingLevel.Note,
                $"{StatusText.Count(pins, "snapshot")} kept in memory",
                "Rows that changed since a snapshot stay in memory until it is released.") { Report = SnapshotReport });
        }
    }

    /// <summary>Looks for tables without a primary key.</summary>
    /// <param name="tables">List of tables.</param>
    /// <param name="findings">Receives a remark.</param>
    private static void CheckKeys(AdminTable tables, List<AdminFinding> findings)
    {
        var names = new List<string>();
        for (var index = 0; index < tables.Rows.Length; index++)
        {
            var row = tables.Row(index);
            if (!row.Flag(NativeQueries.HasKey))
            {
                names.Add(row.Text(AdminNames.Table));
            }
        }

        if (names.Count == 0)
        {
            return;
        }

        var list = $"{string.Join(", ", names[..Math.Min(MaximumNames, names.Count)])}{(names.Count > MaximumNames ? " and others" : string.Empty)}";
        findings.Add(new(
            FindingLevel.Note,
            $"{StatusText.Count(names.Count, "table")} without a primary key",
            $"Rows without a key cannot be told apart, so they are harder to edit and compare: {list}.") { Report = TablesReport });
    }
}
