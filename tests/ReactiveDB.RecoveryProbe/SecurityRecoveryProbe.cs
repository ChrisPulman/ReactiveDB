// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.RecoveryProbe;

/// <summary>Exposes security transaction boundaries to the process-kill tests.</summary>
internal static class SecurityRecoveryProbe
{
    /// <summary>Test key material shared with the parent recovery test.</summary>
    internal const byte EncryptionSeed = 9;

    /// <summary>Stages or acknowledges an atomic security and data change before waiting for termination.</summary>
    /// <param name="path">Disposable database path.</param>
    /// <param name="operation">Security operation.</param>
    /// <param name="commit">Whether to acknowledge the committed transaction.</param>
    /// <param name="encrypted">Whether to use encrypted storage.</param>
    /// <returns>Completion if the parent releases the wait.</returns>
    internal static async Task RunAsync(string path, string operation, bool commit, bool encrypted)
    {
        using var ring = encrypted ? new DatabaseKeyRing("security-probe", System.Security.Cryptography.SHA256.HashData([EncryptionSeed])) : null;
        await using var database = await DatabaseFile.OpenAsync(path, new(), new DatabaseFileOptions { KeyProvider = ring }, CancellationToken.None).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("CREATE TABLE entries (id INTEGER PRIMARY KEY)", CancellationToken.None).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("CREATE ROLE reader", CancellationToken.None).ConfigureAwait(false);
        if (operation != "grant")
        {
            foreach (var sql in Grants())
            {
                _ = await database.ExecuteSqlAsync(sql, CancellationToken.None).ConfigureAwait(false);
            }
        }

        await database.CheckpointPagedAsync(CancellationToken.None).ConfigureAwait(false);
        _ = await database.WriteAsync(
            async (transaction, token) =>
            {
                foreach (var sql in Grants())
                {
                    var change = operation == "grant" ? sql : sql.Replace("GRANT", "REVOKE", StringComparison.Ordinal).Replace(" TO ", " FROM ", StringComparison.Ordinal);
                    _ = await transaction.ExecuteSqlAsync(change, token).ConfigureAwait(false);
                }

                if (operation == "drop")
                {
                    _ = await transaction.ExecuteSqlAsync("DROP ROLE reader", token).ConfigureAwait(false);
                }

                _ = await transaction.ExecuteSqlAsync("INSERT INTO entries VALUES (1)", token).ConfigureAwait(false);
                if (!commit)
                {
                    await Console.Out.WriteLineAsync("staged".AsMemory(), token).ConfigureAwait(false);
                    _ = await Console.In.ReadLineAsync(token).ConfigureAwait(false);
                }
            },
            CancellationToken.None).ConfigureAwait(false);
        await Console.Out.WriteLineAsync("acknowledged").ConfigureAwait(false);
        _ = await Console.In.ReadLineAsync().ConfigureAwait(false);
    }

    /// <summary>Gets the independent privilege records changed together.</summary>
    /// <returns>Grant statements.</returns>
    private static string[] Grants() =>
    [
        "GRANT CONNECT ON DATABASE reactivedb TO reader",
        "GRANT USAGE ON SCHEMA main TO reader",
        "GRANT SELECT ON TABLE entries TO reader",
    ];
}
