// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.Versioning;
using ReactiveDB;

namespace RecoveryDrill;

/// <summary>Assertions for the disposable recovery fixtures.</summary>
internal static class RecoveryChecks
{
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
        string[] expected = includePermissionRetry ? ["checkpoint", "journal", "permission retry"] : ["checkpoint", "journal"];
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
