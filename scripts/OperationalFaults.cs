// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB;
using static OperationalDrill.OperationalFixture;

namespace OperationalDrill;

/// <summary>Faults that run without a special device, account or operating system.</summary>
internal static class OperationalFaults
{
    /// <summary>Log label of a write that its own deadline stopped.</summary>
    private const string TimeoutEvent = "timeout";

    /// <summary>Gets each fault and its name.</summary>
    internal static (string Name, Func<OperationalFixture, DatabaseFile, CancellationToken, Task> Fault)[] All { get; } =
    [
        ("cancelled write", CancelWriteAsync),
        ("failed statement", FailStatementAsync),
        ("write deadline", ExceedDeadlineAsync),
        ("write conflict", ConflictAsync),
        ("blocked publication", BlockPublicationAsync),
        ("cancelled checkpoint", CancelCheckpointAsync),
        ("spill limit", ExhaustSpillAsync),
        ("full diagnostic log", ExhaustLogAsync),
        ("second owner", OpenTwiceAsync),
        ("backup and restore", BackupAsync),
        ("export and import", TransferAsync),
    ];

    /// <summary>Cancels a transaction after it staged a row.</summary>
    /// <param name="fixture">Drill paths.</param>
    /// <param name="file">Open database.</param>
    /// <param name="token">Cancels the drill.</param>
    /// <returns>Completion.</returns>
    private static async Task CancelWriteAsync(OperationalFixture fixture, DatabaseFile file, CancellationToken token)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        await RejectAsync(
            async () => await file.WriteAsync(
                async (transaction, cancellation) =>
                {
                    await transaction.ExecuteSqlAsync(Insert, cancellation);
                    await stop.CancelAsync();
                },
                stop.Token),
            static error => error is OperationCanceledException);
        await RequireEventAsync(file, "rollback", token);
    }

    /// <summary>Fails the second statement of a transaction.</summary>
    /// <param name="fixture">Drill paths.</param>
    /// <param name="file">Open database.</param>
    /// <param name="token">Cancels the drill.</param>
    /// <returns>Completion.</returns>
    private static async Task FailStatementAsync(OperationalFixture fixture, DatabaseFile file, CancellationToken token)
    {
        await RejectAsync(
            async () => await file.WriteAsync(
                static async (transaction, cancellation) =>
                {
                    await transaction.ExecuteSqlAsync(Insert, cancellation);
                    await transaction.ExecuteSqlAsync(Insert, cancellation);
                },
                token),
            static error => error is InvalidOperationException);
        await RequireEventAsync(file, "failed", token);
    }

    /// <summary>Holds a transaction open until its deadline passes.</summary>
    /// <param name="fixture">Drill paths.</param>
    /// <param name="file">Open database.</param>
    /// <param name="token">Cancels the drill.</param>
    /// <returns>Completion.</returns>
    private static async Task ExceedDeadlineAsync(OperationalFixture fixture, DatabaseFile file, CancellationToken token)
    {
        const int deadline = 200;
        await RejectAsync(
            async () => await file.WriteWithRetryAsync(
                static async (transaction, _, cancellation) =>
                {
                    await transaction.ExecuteSqlAsync(Insert, cancellation);
                    await Task.Delay(Timeout.Infinite, cancellation);
                },
                new(1, TimeSpan.Zero, TimeSpan.FromMilliseconds(deadline)),
                token),
            static error => error is OperationCanceledException);
        await RequireEventAsync(file, TimeoutEvent, token);
    }

    /// <summary>Commits a second transaction before the first one publishes.</summary>
    /// <param name="fixture">Drill paths.</param>
    /// <param name="file">Open database.</param>
    /// <param name="token">Cancels the drill.</param>
    /// <returns>Completion.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task ConflictAsync(OperationalFixture fixture, DatabaseFile file, CancellationToken token) =>
        RejectAsync(
            async () => await file.WriteAsync(
                async (transaction, cancellation) =>
                {
                    await transaction.ExecuteSqlAsync(Insert, cancellation);
                    await file.ExecuteSqlAsync("UPDATE \"drill rows\" SET \"the value\" = 'journal' WHERE \"row id\" = 501", cancellation);
                },
                token),
            static error => error is InvalidOperationException);

    /// <summary>Makes the journal destination unusable, as a full or failing volume does, and then releases it.</summary>
    /// <param name="fixture">Drill paths.</param>
    /// <param name="file">Open database.</param>
    /// <param name="token">Cancels the drill.</param>
    /// <returns>Completion.</returns>
    private static async Task BlockPublicationAsync(OperationalFixture fixture, DatabaseFile file, CancellationToken token)
    {
        var next = (file.Current.Version + 1).ToString("D20", CultureInfo.InvariantCulture);
        var blocked = Directory.CreateDirectory(Path.Combine($"{fixture.DatabasePath}.wal", $"{next}.wal"));
        await RejectAsync(async () => await file.ExecuteSqlAsync(Insert, token), static error => error is IOException or UnauthorizedAccessException);
        blocked.Delete();
        await RequireEventAsync(file, "rollback", token);
    }

    /// <summary>Cancels a checkpoint before it replaces the file.</summary>
    /// <param name="fixture">Drill paths.</param>
    /// <param name="file">Open database.</param>
    /// <param name="token">Cancels the drill.</param>
    /// <returns>Completion.</returns>
    private static async Task CancelCheckpointAsync(OperationalFixture fixture, DatabaseFile file, CancellationToken token)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        await stop.CancelAsync();
        await RejectAsync(() => file.CheckpointAsync(stop.Token), static error => error is OperationCanceledException);
    }

    /// <summary>Stops a sort at its temporary file limit and then runs the same sort without the limit.</summary>
    /// <param name="fixture">Drill paths.</param>
    /// <param name="file">Open database.</param>
    /// <param name="token">Cancels the drill.</param>
    /// <returns>Completion.</returns>
    private static async Task ExhaustSpillAsync(OperationalFixture fixture, DatabaseFile file, CancellationToken token)
    {
        const string sort = "SELECT i FROM range(20000) source(i) ORDER BY i DESC";
        const int rows = 20_000;
        await file.ExecuteSqlAsync("SET query_memory_bytes = 65536", token);
        await file.ExecuteSqlAsync("SET query_spill_bytes = 4096", token);
        await RejectAsync(async () => _ = await CountAsync(file, sort, token), static error => error is InvalidOperationException or IOException);
        await file.ExecuteSqlAsync("RESET query_spill_bytes", token);
        Require(await CountAsync(file, sort, token) == rows, "The sort did not finish after the limit was removed.");
        await file.ExecuteSqlAsync("RESET query_memory_bytes", token);
    }

    /// <summary>Fills the log, cancels a scan of it and requires bounded memory, a drop count and working queries.</summary>
    /// <param name="fixture">Drill paths.</param>
    /// <param name="file">Open database.</param>
    /// <param name="token">Cancels the drill.</param>
    /// <returns>Completion.</returns>
    private static async Task ExhaustLogAsync(OperationalFixture fixture, DatabaseFile file, CancellationToken token)
    {
        const int capacity = 8;
        const int queries = 100;
        await file.ExecuteSqlAsync("SET logging_capacity = 8", token);
        for (var index = 0; index < queries; index++)
        {
            Require(await CountAsync(file, "SELECT 1 AS one", token) == 1, "A query failed while the log was full.");
        }

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        await RejectAsync(
            async () =>
            {
                await foreach (var _ in file.Current.QuerySql("SELECT * FROM reactivedb_logs()", stop.Token))
                {
                    await stop.CancelAsync();
                }
            },
            static error => error is OperationCanceledException);
        var before = await StatusAsync(file, token);
        var after = await StatusAsync(file, token);
        Require(before == after, "Reading the log added events to it.");
        Require(before.Retained == capacity && before.Dropped > 0, "The log did not stay within its capacity or count its dropped events.");
        Require(await CountAsync(file, "SELECT 1 AS one", token) == 1, "A query failed after the cancelled log scan.");
    }

    /// <summary>Requires a second handle to be refused while the first one is open.</summary>
    /// <param name="fixture">Drill paths.</param>
    /// <param name="file">Open database.</param>
    /// <param name="token">Cancels the drill.</param>
    /// <returns>Completion.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task OpenTwiceAsync(OperationalFixture fixture, DatabaseFile file, CancellationToken token) =>
        RejectAsync(async () => await (await DatabaseFile.OpenAsync(fixture.DatabasePath, new(), token)).DisposeAsync(), static error => error is IOException);

    /// <summary>Restores a backup to a second file and compares its rows.</summary>
    /// <param name="fixture">Drill paths.</param>
    /// <param name="file">Open database.</param>
    /// <param name="token">Cancels the drill.</param>
    /// <returns>Completion.</returns>
    private static async Task BackupAsync(OperationalFixture fixture, DatabaseFile file, CancellationToken token)
    {
        var backup = Path.Combine(fixture.Folder, "backup.bin");
        var restored = Path.Combine(fixture.Folder, "restored.dbrx");
        await DatabaseBackup.WriteAsync(file.Current, backup, new(), token);
        await using (var source = File.OpenRead(backup))
        {
            await DatabaseRestore.RestoreAsync(source, restored, new(), token);
        }

        await using var copy = await DatabaseFile.OpenAsync(restored, new(), token);
        Require(await ReadAsync(copy.Current, token) == await ReadAsync(file.Current, token), "The restored file has different rows.");
    }

    /// <summary>Imports an export to a second file, reopens it and compares its rows.</summary>
    /// <param name="fixture">Drill paths.</param>
    /// <param name="file">Open database.</param>
    /// <param name="token">Cancels the drill.</param>
    /// <returns>Completion.</returns>
    private static async Task TransferAsync(OperationalFixture fixture, DatabaseFile file, CancellationToken token)
    {
        file.FileTransferRoot = fixture.Folder;
        await file.ExecuteSqlAsync("EXPORT DATABASE 'transfer'", token);
        var path = Path.Combine(fixture.Folder, "imported.dbrx");
        await using (var target = await DatabaseFile.OpenAsync(path, new(), token))
        {
            target.FileTransferRoot = fixture.Folder;
            await target.ExecuteSqlAsync("IMPORT DATABASE 'transfer'", token);
        }

        await using var copy = await DatabaseFile.OpenAsync(path, new(), token);
        Require(await ReadAsync(copy.Current, token) == await ReadAsync(file.Current, token), "The imported file has different rows.");
    }

    /// <summary>Counts the rows of a query.</summary>
    /// <param name="file">Open database.</param>
    /// <param name="sql">Query.</param>
    /// <param name="token">Cancels the scan.</param>
    /// <returns>Row count.</returns>
    private static async Task<int> CountAsync(DatabaseFile file, string sql, CancellationToken token)
    {
        var count = 0;
        await foreach (var _ in file.Current.QuerySql(sql, token))
        {
            count++;
        }

        return count;
    }

    /// <summary>Requires a fault to be visible in the diagnostic log.</summary>
    /// <param name="file">Open database.</param>
    /// <param name="message">Event label.</param>
    /// <param name="token">Cancels the scan.</param>
    /// <returns>Completion.</returns>
    private static async Task RequireEventAsync(DatabaseFile file, string message, CancellationToken token) =>
        Require(await CountAsync(file, $"SELECT * FROM reactivedb_logs() WHERE message = '{message}'", token) > 0, $"The log has no {message} event.");

    /// <summary>Reads the log counters.</summary>
    /// <param name="file">Open database.</param>
    /// <param name="token">Cancels the scan.</param>
    /// <returns>Retained and dropped events.</returns>
    private static async Task<(int Retained, long Dropped)> StatusAsync(DatabaseFile file, CancellationToken token)
    {
        var result = (Retained: 0, Dropped: 0L);
        await foreach (var row in file.Current.QuerySql("SELECT * FROM reactivedb_log_status()", token))
        {
            result = (Convert.ToInt32(row["retained_events"], CultureInfo.InvariantCulture), Convert.ToInt64(row["dropped_events"], CultureInfo.InvariantCulture));
        }

        return result;
    }
}
