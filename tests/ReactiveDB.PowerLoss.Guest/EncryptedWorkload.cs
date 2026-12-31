// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Text;

namespace ReactiveDB.PowerLoss.Guest;

/// <summary>Encrypted database and data-key rotation crash workloads.</summary>
internal static class EncryptedWorkload
{
    /// <summary>Shared prefix of every stored payload.</summary>
    private const string Marker = "R07-secret-value-";

    /// <summary>Commits under the old key and signals the requested rotation boundary.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="commits">Row count.</param>
    /// <param name="every">Checkpoint interval.</param>
    /// <param name="device">Host port.</param>
    /// <param name="command">Cut profile.</param>
    /// <param name="send">Host event writer.</param>
    /// <param name="payload">Exact row contents.</param>
    /// <returns>Completion on failure only.</returns>
    internal static async Task RunAsync(string path, int commits, int every, string device, string command, Func<FileStream, string, Task> send, Func<long, string> payload)
    {
        await using var ack = new FileStream(device, FileMode.Open, FileAccess.Write, FileShare.ReadWrite, 1);
        using var ring = new DatabaseKeyRing("old", Key("old"));
        await using var database = await DatabaseFile.OpenAsync(path, new(), new DatabaseFileOptions { KeyProvider = ring }, CancellationToken.None).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("CREATE TABLE items (id BIGINT PRIMARY KEY, payload VARCHAR)", CancellationToken.None).ConfigureAwait(false);
        await send(ack, $"ACK {database.Current.Version} 0").ConfigureAwait(false);
        for (var id = 1; id <= commits; id++)
        {
            _ = await database.ExecuteSqlAsync($"INSERT INTO items VALUES ({id}, '{Marker}{payload(id)}')", CancellationToken.None).ConfigureAwait(false);
            await send(ack, $"ACK {database.Current.Version} {id}").ConfigureAwait(false);
            if (id % every != 0)
            {
                continue;
            }

            await database.CheckpointPagedAsync(CancellationToken.None).ConfigureAwait(false);
            await send(ack, $"CKPT {database.Current.Version} paged").ConfigureAwait(false);
        }

        if (command == "run-before")
        {
            await send(ack, "BEFORE").ConfigureAwait(false);
        }
        else if (command is "run-during" or "run-after")
        {
            ring.Rotate("new", Key("new"));
            await send(ack, "ROTATING").ConfigureAwait(false);
            if (command == "run-during")
            {
                await ObserveAsync(database, ack, send).ConfigureAwait(false);
            }
            else
            {
                await database.RotateDataKeyAsync(CancellationToken.None).ConfigureAwait(false);
                await send(ack, "ROTATED").ConfigureAwait(false);
            }
        }
        else
        {
            await send(ack, "DONE").ConfigureAwait(false);
        }

        await new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously).Task.ConfigureAwait(false);
    }

    /// <summary>Checks for plaintext and requires one usable key for a published database.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="verify">Exact row verifier.</param>
    /// <returns>Host verdict fields.</returns>
    internal static async Task<string> CheckAsync(string path, Func<DatabaseSnapshot, string, Task<(long Rows, string Prefix)>> verify)
    {
        // Inspect staging files before normal open has a chance to discard them.
        var directory = Path.GetDirectoryName(path)!;
        if (Directory.Exists(directory))
        {
            foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
            {
                var bytes = await File.ReadAllBytesAsync(file).ConfigureAwait(false);
                if (bytes.AsSpan().IndexOf("R07-secret-value-"u8) >= 0 || bytes.AsSpan().IndexOf(Encoding.Unicode.GetBytes(Marker)) >= 0)
                {
                    return "RESULT plaintext=found";
                }
            }
        }

        if (!File.Exists(path))
        {
            return Directory.Exists($"{path}.wal") && Directory.GetFiles($"{path}.wal", "*.wal").Length != 0
                ? "RESULT open=orphan-journal"
                : "RESULT open=absent version=0 prefix=ok integrity=absent plaintext=clear";
        }

        var old = await ProbeAsync(path, "old", verify).ConfigureAwait(false);
        var fresh = await ProbeAsync(path, "new", verify).ConfigureAwait(false);
        return (old is null) == (fresh is null) ? "RESULT open=ambiguous-or-unreadable" : old ?? fresh!;
    }

    /// <summary>Derives public, disposable experiment keys.</summary>
    /// <param name="name">Wrapping key identifier.</param>
    /// <returns>Test key bytes.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static byte[] Key(string name) => SHA256.HashData(Encoding.ASCII.GetBytes($"R07-test-key-{name}"));

    /// <summary>Signal only an observed pending envelope. Missing the window fails the recording.</summary>
    /// <param name="database">Live database.</param>
    /// <param name="ack">Host port.</param>
    /// <param name="send">Host event writer.</param>
    /// <returns>Completion if the rotation finishes before the cut.</returns>
    private static async Task ObserveAsync(DatabaseFile database, FileStream ack, Func<FileStream, string, Task> send)
    {
        var rotation = Task.Run(async () => await database.RotateDataKeyAsync(CancellationToken.None).ConfigureAwait(false));
        while (!rotation.IsCompleted && database.EncryptionStatus is not { RotationPending: true })
        {
            Thread.SpinWait(1);
        }

        if (!rotation.IsCompleted)
        {
            await send(ack, "PENDING").ConfigureAwait(false);
        }

        await rotation.ConfigureAwait(false);
        await send(ack, "FAIL missed pending cut").ConfigureAwait(false);
    }

    /// <summary>Authenticates, recovers and checks the row prefix with a single key.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="name">Only available key.</param>
    /// <param name="verify">Exact row verifier.</param>
    /// <returns>Report or null if this key was rejected.</returns>
    private static async Task<string?> ProbeAsync(string path, string name, Func<DatabaseSnapshot, string, Task<(long Rows, string Prefix)>> verify)
    {
        using var ring = new DatabaseKeyRing(name, Key(name));
        DatabaseSnapshot verified;
        try
        {
            verified = await DatabaseIntegrity.CheckAsync(path, new(), ring, CancellationToken.None).ConfigureAwait(false);
        }
        catch (DatabaseKeyException)
        {
            return null;
        }

        await using var database = await DatabaseFile.OpenAsync(path, new(), new DatabaseFileOptions { KeyProvider = ring }, CancellationToken.None).ConfigureAwait(false);
        var status = database.EncryptionStatus!.Value;
        var (rows, prefix) = await verify(database.Current, Marker).ConfigureAwait(false);
        var integrity = verified.Version == database.Current.Version && status.KeyId == name ? "ok" : "mismatch";
        return $"RESULT open=ok version={verified.Version} rows={rows} prefix={prefix} integrity={integrity} key={name} pending={status.RotationPending} plaintext=clear";
    }
}
