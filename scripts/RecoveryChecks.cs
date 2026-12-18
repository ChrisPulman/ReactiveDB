// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.Versioning;
using ReactiveDB;

namespace RecoveryDrill;

/// <summary>Assertions for the disposable recovery fixtures.</summary>
internal static class RecoveryChecks
{
    /// <summary>Value written before the baseline checkpoint.</summary>
    private const string CheckpointRow = "checkpoint";

    /// <summary>Value written to the first journal segment.</summary>
    private const string JournalRow = "journal";

    /// <summary>Measures published file growth and verifies pruning without changing the commit.</summary>
    /// <param name="path">Path to a disposable restored checkpoint.</param>
    /// <param name="schema">Schema to use for recovery.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Completion of the drill.</returns>
    /// <exception cref="InvalidOperationException">Checkpointing did not preserve the commit or prune its WAL.</exception>
    internal static async Task VerifyCheckpointGrowthAsync(string path, DatabaseSchema schema, CancellationToken token)
    {
        const int Writes = 8;
        var checkpointBytes = new FileInfo(path).Length;
        var wal = $"{path}.wal";
        long version;
        await using (var database = await DatabaseFile.OpenAsync(path, schema, token))
        {
            for (var index = 0; index < Writes; index++)
            {
                await database.ExecuteSqlAsync("INSERT INTO drill SELECT MAX(id) + 1, 'growth fixture' FROM drill", token);
            }

            var segments = Directory.GetFiles(wal);
            if (segments.Length != Writes || new FileInfo(path).Length != checkpointBytes)
            {
                throw new InvalidOperationException("The writes did not grow the WAL independently of the checkpoint.");
            }

            long journalBytes = 0;
            foreach (var segment in segments)
            {
                journalBytes += new FileInfo(segment).Length;
            }

            version = database.Current.Version;
            await database.CheckpointAsync(token);
            if (Directory.Exists(wal) && Directory.GetFiles(wal).Length != 0)
            {
                throw new InvalidOperationException("Checkpoint did not prune the covered WAL segments.");
            }

            await Console.Out.WriteLineAsync(
                $"Growth fixture: old checkpoint={checkpointBytes} bytes, {Writes} WAL segments={journalBytes} bytes, new checkpoint={new FileInfo(path).Length} bytes.".AsMemory(),
                token);
        }

        await VerifyGrowthRowsAsync(await DatabaseIntegrity.CheckAsync(path, schema, token), version, Writes, token);
        await Console.Out.WriteLineAsync("PASS: checkpoint pruned the WAL without losing recovered rows or changing the version.".AsMemory(), token);
    }

    /// <summary>Verifies that a denied journal write leaves a recoverable database and can be retried.</summary>
    /// <param name="path">Path to the disposable source checkpoint.</param>
    /// <param name="segment">Path to its only published journal segment.</param>
    /// <param name="schema">Schema to use for recovery.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Completion of the drill.</returns>
    /// <exception cref="InvalidOperationException">Published files or recovered versions do not match the expected state.</exception>
    [UnsupportedOSPlatform("windows")]
    internal static async Task VerifyJournalPermissionRecoveryAsync(string path, string segment, DatabaseSchema schema, CancellationToken token)
    {
        const string Insert = "INSERT INTO drill VALUES (3, 'permission retry')";
        var journal = $"{path}.wal";
        var checkpoint = await File.ReadAllBytesAsync(path, token);
        var published = await File.ReadAllBytesAsync(segment, token);
        long version;
        await using (var database = await DatabaseFile.OpenAsync(path, schema, token))
        {
            version = database.Current.Version;
            await VerifyRejectedWriteAsync(database, journal, Insert, token);
            var checkpointAfterFailure = await File.ReadAllBytesAsync(path, token);
            var publishedAfterFailure = await File.ReadAllBytesAsync(segment, token);
            if (!Directory.EnumerateFileSystemEntries(journal).SequenceEqual([segment])
                || !checkpoint.AsSpan().SequenceEqual(checkpointAfterFailure)
                || !published.AsSpan().SequenceEqual(publishedAfterFailure))
            {
                throw new InvalidOperationException("A rejected commit changed the checkpoint or journal.");
            }
        }

        await using (var database = await DatabaseFile.OpenAsync(path, schema, token))
        {
            if (database.Current.Version != version)
            {
                throw new InvalidOperationException("Reopening after permission denial recovered the wrong version.");
            }

            await VerifyAsync(database.Current);
            await database.ExecuteSqlAsync(Insert, token);
        }

        await using var reopened = await DatabaseFile.OpenAsync(path, schema, token);
        if (reopened.Current.Version != version + 1)
        {
            throw new InvalidOperationException("Reopening after the retry did not recover exactly one additional commit.");
        }

        await VerifyAsync(reopened.Current, includePermissionRetry: true);
        await Console.Out.WriteLineAsync(
            "PASS: journal permission denial preserved the committed snapshot and files; restoring permissions allowed one commit.".AsMemory(),
            token);
    }

    /// <summary>Checks the complete recovered row set.</summary>
    /// <param name="snapshot">Recovered database snapshot.</param>
    /// <param name="includePermissionRetry">Whether the permission retry should be present.</param>
    /// <returns>Completion of the check.</returns>
    /// <exception cref="InvalidOperationException">The recovered rows do not match the expected contents.</exception>
    internal static async Task VerifyAsync(DatabaseSnapshot snapshot, bool includePermissionRetry = false)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        string[] expected = includePermissionRetry ? [CheckpointRow, JournalRow, "permission retry"] : [CheckpointRow, JournalRow];
        var count = 0;
        await foreach (var row in snapshot.QuerySql("SELECT id, value FROM drill ORDER BY id", CancellationToken.None))
        {
            count++;
            if (count > expected.Length || Convert.ToInt64(row["id"]) != count || !Equals(row["value"], expected[count - 1]))
            {
                throw new InvalidOperationException("Recovered row content differs from the commit.");
            }
        }

        if (count != expected.Length)
        {
            throw new InvalidOperationException("Recovered row count differs from the commit.");
        }
    }

    /// <summary>Checks every row and the version recovered after WAL pruning.</summary>
    /// <param name="recovered">Integrity-checked checkpoint.</param>
    /// <param name="version">Version before checkpointing.</param>
    /// <param name="writes">Number of rows added to the baseline.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Completion of the check.</returns>
    /// <exception cref="InvalidOperationException">The recovered version or rows differ.</exception>
    private static async Task VerifyGrowthRowsAsync(DatabaseSnapshot recovered, long version, int writes, CancellationToken token)
    {
        const int BaselineRows = 2;
        var count = 0;
        await foreach (var row in recovered.QuerySql("SELECT id, value FROM drill ORDER BY id", token))
        {
            count++;
            var expected = count switch { 1 => CheckpointRow, BaselineRows => JournalRow, _ => "growth fixture" };
            if (Convert.ToInt64(row["id"]) != count || !Equals(row["value"], expected))
            {
                throw new InvalidOperationException("Post-checkpoint integrity recovered unexpected rows.");
            }
        }

        if (count != writes + BaselineRows || recovered.Version != version)
        {
            throw new InvalidOperationException("Checkpointing changed the recovered version or row count.");
        }
    }

    /// <summary>Removes write permission until a write has been rejected, then restores it.</summary>
    /// <param name="database">The open disposable database.</param>
    /// <param name="journal">Its journal directory.</param>
    /// <param name="sql">The write statement that must be rejected.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Completion of the check.</returns>
    /// <exception cref="InvalidOperationException">The write is accepted or the snapshot changes.</exception>
    [UnsupportedOSPlatform("windows")]
    private static async Task VerifyRejectedWriteAsync(DatabaseFile database, string journal, string sql, CancellationToken token)
    {
        var before = database.Current;
        var originalMode = File.GetUnixFileMode(journal);
        File.SetUnixFileMode(journal, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            await database.ExecuteSqlAsync(sql, token);
            throw new InvalidOperationException("Commit succeeded without journal directory write permission; run this drill as an unprivileged user.");
        }
        catch (UnauthorizedAccessException)
        {
            if (!ReferenceEquals(before, database.Current))
            {
                throw new InvalidOperationException("A rejected commit changed the current snapshot.");
            }
        }
        finally
        {
            File.SetUnixFileMode(journal, originalMode);
        }
    }
}
