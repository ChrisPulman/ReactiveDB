// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;

namespace ReactiveDB.Drills;

/// <summary>Disposable child workload for the process-kill crash test; it runs until the parent kills it.</summary>
internal static class ProcessKillCrashWorkload
{
    /// <summary>Database file name in the working directory.</summary>
    internal const string DatabaseName = "crash.dbrx";

    /// <summary>Parquet export file name.</summary>
    internal const string ExportName = "export.parquet";

    /// <summary>Table snapshot file name.</summary>
    internal const string TableName = "table.json";

    /// <summary>Placeholder for acknowledgements without a file.</summary>
    internal const string NoFile = "-";

    /// <summary>Acknowledged commit; the value is the committed version.</summary>
    internal const string Commit = "COMMIT";

    /// <summary>Acknowledged checkpoint; the value is the checkpointed version.</summary>
    internal const string Checkpoint = "CHECKPOINT";

    /// <summary>Acknowledged backup; the value is the captured version.</summary>
    internal const string Backup = "BACKUP";

    /// <summary>Acknowledged restore; the value is the restored version.</summary>
    internal const string Restore = "RESTORE";

    /// <summary>Acknowledged Parquet export; the value is the exported row count.</summary>
    internal const string Export = "PARQUET";

    /// <summary>Acknowledged table snapshot; the value is the saved row count.</summary>
    internal const string Snapshot = "TABLE";

    /// <summary>Identifier column.</summary>
    internal const string IdColumn = "id";

    /// <summary>Payload column.</summary>
    internal const string PayloadColumn = "payload";

    /// <summary>Reads every row in identifier order.</summary>
    internal const string RowsQuery = "SELECT id, payload FROM items ORDER BY id";

    /// <summary>Backup file name prefix.</summary>
    private const string BackupPrefix = "backup-";

    /// <summary>Restored database file name prefix.</summary>
    private const string RestorePrefix = "restored-";

    /// <summary>Commits between checkpoints.</summary>
    private const int CheckpointEvery = 3;

    /// <summary>Commits between backup and restore pairs.</summary>
    private const int BackupEvery = 4;

    /// <summary>Commits between Parquet exports.</summary>
    private const int ExportEvery = 5;

    /// <summary>Commits between table snapshots.</summary>
    private const int SnapshotEvery = 2;

    /// <summary>Checkpoint layouts cycled by the workload.</summary>
    private const int Layouts = 3;

    /// <summary>Upper bound on rows, far beyond any kill point.</summary>
    private const int MaximumRows = 1_000_000;

    /// <summary>Exact Parquet export columns.</summary>
    private static readonly Dictionary<string, Type> ParquetSchema = new(StringComparer.Ordinal) { [IdColumn] = typeof(long), [PayloadColumn] = typeof(string) };

    /// <summary>Derives exact row contents from the row number.</summary>
    /// <param name="id">Row identifier.</param>
    /// <returns>The payload.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static string Payload(long id) => Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes($"r07:{id}")));

    /// <summary>Commits and maintains the database in the current directory until killed.</summary>
    /// <returns>Never completes normally before the row bound.</returns>
    internal static async Task RunAsync()
    {
        var token = CancellationToken.None;
        await using var database = await DatabaseFile.OpenAsync(DatabaseName, new(), token);
        if (database.Current.Version == 0)
        {
            _ = await database.ExecuteSqlAsync("CREATE TABLE items (id BIGINT PRIMARY KEY, payload VARCHAR)", token);
            await AcknowledgeAsync(Commit, database.Current.Version, NoFile);
        }

        var existing = new int[database.Current.Version - 1];
        for (var index = 0; index < existing.Length; index++)
        {
            existing[index] = index + 1;
        }

        var table = new Table<int, int>(static row => row);
        _ = await table.InsertAsync(existing, token);
        for (var id = (int)database.Current.Version; id < MaximumRows; id++)
        {
            _ = await database.ExecuteSqlAsync($"INSERT INTO items VALUES ({id}, '{Payload(id)}')", token);
            await AcknowledgeAsync(Commit, database.Current.Version, NoFile);
            _ = await table.InsertAsync([id], token);
            await MaintainAsync(database, table, id, token);
        }
    }

    /// <summary>Prints one acknowledgement after the acknowledged call returned; the trailing dot marks a complete line.</summary>
    /// <param name="kind">Acknowledgement kind.</param>
    /// <param name="value">Acknowledged version or row count.</param>
    /// <param name="file">Published file, or <see cref="NoFile"/>.</param>
    /// <returns>Completion of the write.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Task AcknowledgeAsync(string kind, long value, string file) =>
        Console.Out.WriteLineAsync($"{kind} {value.ToString(CultureInfo.InvariantCulture)} {file} .");

    /// <summary>Runs the scheduled checkpoint, backup and restore, Parquet export, and table snapshot after one commit.</summary>
    /// <param name="database">Open database.</param>
    /// <param name="table">In-memory table mirroring the committed identifiers.</param>
    /// <param name="id">Committed row.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Completion.</returns>
    private static async Task MaintainAsync(DatabaseFile database, Table<int, int> table, int id, CancellationToken token)
    {
        var version = database.Current.Version;
        if (id % CheckpointEvery == 0)
        {
            var checkpoint = (id / CheckpointEvery % Layouts) switch
            {
                0 => database.CheckpointAsync(token),
                1 => database.CheckpointPagedAsync(token),
                _ => database.CheckpointFormat3Async(token),
            };
            await checkpoint;
            await AcknowledgeAsync(Checkpoint, version, NoFile);
        }

        if (id % BackupEvery == 0)
        {
            await CopyAsync(database.Current, version, token);
        }

        if (id % ExportEvery == 0)
        {
            await AcknowledgeAsync(Export, await Parquet.ExportAsync(database.Current.QuerySql(RowsQuery, token), ParquetSchema, ExportName, token), NoFile);
        }

        if (id % SnapshotEvery != 0)
        {
            return;
        }

        await TableStorage.SaveAsync(table, TableName, ProcessKillCrashJson.Default.Int32Array, token);
        await AcknowledgeAsync(Snapshot, table.Current.Rows.Count, NoFile);
    }

    /// <summary>Backs up a committed version and restores that backup to a new database, acknowledging each.</summary>
    /// <param name="snapshot">Committed state.</param>
    /// <param name="version">Committed version.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Completion.</returns>
    private static async Task CopyAsync(DatabaseSnapshot snapshot, long version, CancellationToken token)
    {
        var backup = $"{BackupPrefix}{version}{DatabaseFile.FileExtension}";
        await DatabaseBackup.WriteAsync(snapshot, backup, new(), token);
        await AcknowledgeAsync(Backup, version, backup);
        var restored = $"{RestorePrefix}{version}{DatabaseFile.FileExtension}";
        await using (var source = File.OpenRead(backup))
        {
            await DatabaseRestore.RestoreAsync(source, restored, new(), token);
        }

        await AcknowledgeAsync(Restore, version, restored);
    }
}
