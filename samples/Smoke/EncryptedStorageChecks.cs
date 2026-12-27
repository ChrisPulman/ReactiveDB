// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using ReactiveDB;

namespace Smoke;

/// <summary>Exercises encrypted database files and both key rotations in the packaged native consumer.</summary>
internal static class EncryptedStorageChecks
{
    /// <summary>Text that must not appear in any stored file.</summary>
    private const string Marker = "smoke-secret-text";

    /// <summary>Writes, rotates, backs up and reopens an encrypted database.</summary>
    /// <returns>Smoke verification completion.</returns>
    /// <exception cref="InvalidOperationException">A stored file exposes text, a wrong key is accepted or a row is missing.</exception>
    internal static async Task VerifyAsync()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "vault.dbrx");
            var backup = Path.Combine(directory.FullName, "backup.dbrx");
            using var first = new DatabaseKeyRing("first", RandomNumberGenerator.GetBytes(DatabaseKeyRing.KeySize));
            using var second = new DatabaseKeyRing("second", RandomNumberGenerator.GetBytes(DatabaseKeyRing.KeySize));
            await CreateAsync(path, backup, first).ConfigureAwait(false);
            foreach (var file in Directory.GetFiles(directory.FullName, "*", SearchOption.AllDirectories))
            {
                if ((await File.ReadAllBytesAsync(file).ConfigureAwait(false)).AsSpan().IndexOf("smoke-secret-text"u8) >= 0)
                {
                    throw new InvalidOperationException("An encrypted database file contains plaintext.");
                }
            }

            await RejectAsync(path, second).ConfigureAwait(false);
            await RejectAsync(path, null).ConfigureAwait(false);
            const int rowsAfterBackup = 2;
            await CountAsync(path, first, rowsAfterBackup).ConfigureAwait(false);
            await CountAsync(backup, first, 1).ConfigureAwait(false);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Creates the database, publishes each checkpoint format and rotates both keys.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="backup">Backup path.</param>
    /// <param name="ring">Host keys.</param>
    /// <returns>Completion.</returns>
    private static async Task CreateAsync(string path, string backup, DatabaseKeyRing ring)
    {
        var options = new DatabaseFileOptions { KeyProvider = ring };
        await using var database = await DatabaseFile.OpenAsync(path, new(), options, CancellationToken.None).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("CREATE TABLE vault (id INTEGER PRIMARY KEY, note VARCHAR)", CancellationToken.None).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync($"INSERT INTO vault VALUES (1, '{Marker}')", CancellationToken.None).ConfigureAwait(false);
        await database.CheckpointAsync(CancellationToken.None).ConfigureAwait(false);
        await database.CheckpointPagedAsync(CancellationToken.None).ConfigureAwait(false);
        await DatabaseBackup.WriteAsync(database.Current, backup, new(), ring, CancellationToken.None).ConfigureAwait(false);
        ring.Rotate("rotated", RandomNumberGenerator.GetBytes(DatabaseKeyRing.KeySize));
        await database.RotateWrappingKeyAsync(CancellationToken.None).ConfigureAwait(false);
        await database.CheckpointFormat3Async(CancellationToken.None).ConfigureAwait(false);
        await database.RotateDataKeyAsync(CancellationToken.None).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync($"INSERT INTO vault VALUES (2, '{Marker}')", CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>Checks that unsuitable keys do not open the database.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="provider">Unsuitable keys, or null.</param>
    /// <returns>Completion.</returns>
    /// <exception cref="InvalidOperationException">The database opened.</exception>
    private static async Task RejectAsync(string path, DatabaseKeyRing? provider)
    {
        try
        {
            var options = new DatabaseFileOptions { KeyProvider = provider };
            await using var database = await DatabaseFile.OpenAsync(path, new(), options, CancellationToken.None).ConfigureAwait(false);
        }
        catch (DatabaseKeyException)
        {
            return;
        }

        throw new InvalidOperationException("An encrypted database opened without its key.");
    }

    /// <summary>Reopens a database and checks its rows.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="ring">Host keys.</param>
    /// <param name="expected">Expected rows.</param>
    /// <returns>Completion.</returns>
    /// <exception cref="InvalidOperationException">A row is missing or changed.</exception>
    private static async Task CountAsync(string path, DatabaseKeyRing ring, int expected)
    {
        var options = new DatabaseFileOptions { KeyProvider = ring };
        await using var database = await DatabaseFile.OpenAsync(path, new(), options, CancellationToken.None).ConfigureAwait(false);
        var rows = await database.Current.QuerySql($"SELECT id FROM vault WHERE note = '{Marker}'", CancellationToken.None).CountAsync().ConfigureAwait(false);
        if (rows != expected)
        {
            throw new InvalidOperationException("An encrypted database lost rows.");
        }
    }
}
