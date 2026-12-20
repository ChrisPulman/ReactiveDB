// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;

namespace ReactiveDB.Verification;

/// <summary>Checks that a released package refuses checkpoints and journal segments holding user schemas or macros.</summary>
internal static class ReleasedCatalogGate
{
    /// <summary>Report prefix of a refused open.</summary>
    private const string Rejected = "rejected=System.IO.InvalidDataException:";

    /// <summary>
    /// Adds a macro and a schema to a copied released pair with the current library. The released reader must refuse the gated
    /// journal segment and checkpoint without changing any file, and must read the database again once both are dropped.
    /// </summary>
    /// <param name="path">Copied released checkpoint.</param>
    /// <param name="read">Runs the released reader on a checkpoint and returns its report.</param>
    /// <param name="alpha3">Whether the released package validates payloads before reading them, as alpha.3 does.</param>
    /// <returns>Verification completion.</returns>
    internal static async Task VerifyAsync(string path, Func<string, Task<string>> read, bool alpha3)
    {
        await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            _ = await database.ExecuteBatchAsync("CREATE MACRO twice(x) AS x * 2; CREATE SCHEMA s", CancellationToken.None);
        }

        // Every release checks the payload tag before it reads an entry of that payload.
        const string malformed = $"{Rejected}Malformed recovery payload.";
        await ExpectUnchangedAsync(read, path, alpha3 ? malformed : $"{Rejected}Unexpected journal format, version or parent commit.", "gated journal segment");
        await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            await database.CheckpointAsync(CancellationToken.None);
        }

        await ExpectUnchangedAsync(read, path, alpha3 ? malformed : $"{Rejected}Unsupported ReactiveDB checkpoint format.", "gated checkpoint");
        string plain;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            _ = await database.ExecuteBatchAsync("DROP MACRO twice; DROP SCHEMA s", CancellationToken.None);
            await database.CheckpointAsync(CancellationToken.None);
            var rows = new List<string>();
            await foreach (var row in database.Current.QuerySql("SELECT id, name FROM items ORDER BY id", CancellationToken.None))
            {
                rows.Add($"{row["id"]}:{row["name"]}");
            }

            plain = $"version={database.Current.Version};rows={string.Join(',', rows)}";
        }

        var report = await read(path);
        Require(report == plain, $"Expected '{plain}' after dropping the definitions but the released package reported '{report}'.");
        await Console.Out.WriteLineAsync($"PASS: released package reads the checkpoint after the definitions are dropped: {report}");
    }

    /// <summary>Runs the released reader, requiring its report and byte-identical files.</summary>
    /// <param name="read">Released reader.</param>
    /// <param name="path">Checkpoint path.</param>
    /// <param name="expected">Expected report.</param>
    /// <param name="description">File being refused.</param>
    /// <returns>Verification completion.</returns>
    private static async Task ExpectUnchangedAsync(Func<string, Task<string>> read, string path, string expected, string description)
    {
        var before = await FingerprintAsync(path);
        var report = await read(path);
        Require(report == expected, $"Expected '{expected}' for the {description} but the released package reported '{report}'.");
        Require(await FingerprintAsync(path) == before, $"Reading the {description} changed the database files.");
        await Console.Out.WriteLineAsync($"PASS: released package refuses a {description}: {report}");
    }

    /// <summary>Lists every file of the database with its SHA-256.</summary>
    /// <param name="path">Checkpoint path.</param>
    /// <returns>Ordered names and hashes.</returns>
    private static async Task<string> FingerprintAsync(string path)
    {
        var parts = new List<string>();
        foreach (var file in Directory.GetFiles(Path.GetDirectoryName(path)!, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            parts.Add($"{file}={Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(file)))}");
        }

        return string.Join(';', parts);
    }

    /// <summary>Throws on a failed acceptance condition.</summary>
    /// <param name="condition">Condition that must hold.</param>
    /// <param name="message">Failure description.</param>
    /// <exception cref="InvalidOperationException">The condition is false.</exception>
    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
