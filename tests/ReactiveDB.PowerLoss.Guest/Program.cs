// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using ReactiveDB;
using ReactiveDB.PowerLoss.Guest;

// Guest workload for the R07 machine-interruption experiment. It runs inside a disposable virtual machine only.
//   run <database> <commits> <checkpoint-every> <ack-device>: commits rows, checkpoints, backs up and restores, and reports each acknowledgement to the host.
//   check <database>: recovers the database and every backup and restored copy beside it, and prints one RESULT line describing them.
const int UsageError = 2;

const int RunArguments = 5;

const int CheckArguments = 2;

const string BackupPrefix = "backup-";

const string RestorePrefix = "restored-";

if (args.Length == RunArguments && args[0] is "run-encrypted" or "run-before" or "run-during" or "run-after")
{
    await EncryptedWorkload.RunAsync(args[1], Parse(args[2]), Parse(args[3]), args[4], args[0], SendAsync, Payload).ConfigureAwait(false);
    return 0;
}

if (args.Length == CheckArguments && args[0] == "check-encrypted")
{
    await Console.Out.WriteLineAsync(await EncryptedWorkload.CheckAsync(args[1], VerifyRowsAsync).ConfigureAwait(false)).ConfigureAwait(false);
    return 0;
}

if (args.Length == RunArguments && args[0] == "run-paged")
{
    await PagedWorkload.RunAsync(args[1], Parse(args[2]), args[4], SendAsync).ConfigureAwait(false);
    return 0;
}

if (args.Length == CheckArguments && args[0] == "check-paged")
{
    await Console.Out.WriteLineAsync(await PagedWorkload.CheckAsync(args[1]).ConfigureAwait(false)).ConfigureAwait(false);
    return 0;
}

if (args.Length == RunArguments && args[0] == "run")
{
    await RunAsync(args[1], Parse(args[2]), Parse(args[3]), args[4]).ConfigureAwait(false);
    return 0;
}

if (args.Length == CheckArguments && args[0] == "check")
{
    await Console.Out.WriteLineAsync(await CheckAsync(args[1]).ConfigureAwait(false)).ConfigureAwait(false);
    return 0;
}

await Console.Error.WriteLineAsync("Usage: run[-profile] <database> <commits> <checkpoint-every> <ack-device> | check[-profile] <database>").ConfigureAwait(false);

return UsageError;

// Commits one row per transaction and reports each successful return outside the failure domain.
static async Task RunAsync(string path, int commits, int checkpointEvery, string device)
{
    await using var ack = new FileStream(device, FileMode.Open, FileAccess.Write, FileShare.ReadWrite, 1);
    await using var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None).ConfigureAwait(false);
    _ = await database.ExecuteSqlAsync("CREATE TABLE items (id BIGINT PRIMARY KEY, payload VARCHAR)", CancellationToken.None).ConfigureAwait(false);
    await SendAsync(ack, $"ACK {database.Current.Version} 0").ConfigureAwait(false);
    for (var id = 1; id <= commits; id++)
    {
        _ = await database.ExecuteSqlAsync($"INSERT INTO items VALUES ({id}, '{Payload(id)}')", CancellationToken.None).ConfigureAwait(false);
        await SendAsync(ack, $"ACK {database.Current.Version} {id}").ConfigureAwait(false);
        if (id % checkpointEvery != 0)
        {
            continue;
        }

        const int layouts = 3;
        var layout = id / checkpointEvery % layouts;
        var checkpoint = layout switch
        {
            0 => database.CheckpointAsync(CancellationToken.None),
            1 => database.CheckpointPagedAsync(CancellationToken.None),
            _ => database.CheckpointFormat3Async(CancellationToken.None),
        };
        await checkpoint.ConfigureAwait(false);
        await SendAsync(ack, $"CKPT {database.Current.Version} {layout}").ConfigureAwait(false);
        await CopyAsync(database, path, ack).ConfigureAwait(false);
    }

    await SendAsync(ack, "DONE").ConfigureAwait(false);
    await Task.Delay(Timeout.Infinite).ConfigureAwait(false);
}

// Recovers and verifies that the state is an exact prefix of the deterministic workload.
static async Task<string> CheckAsync(string path)
{
    if (!File.Exists(path) && !Directory.Exists($"{path}.wal"))
    {
        return $"RESULT open=absent version=0 rows=-1 prefix=ok integrity=absent {await CopiesAsync(path).ConfigureAwait(false)}";
    }

    var integrity = await IntegrityAsync(path).ConfigureAwait(false);
    try
    {
        await using var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None).ConfigureAwait(false);
        var snapshot = database.Current;
        var (rows, prefix) = snapshot.Version == 0 ? (-1L, "ok") : await VerifyRowsAsync(snapshot).ConfigureAwait(false);
        return $"RESULT open=ok version={snapshot.Version} rows={rows} prefix={prefix} integrity={integrity} {await CopiesAsync(path).ConfigureAwait(false)}";
    }
    catch (Exception error) when (error is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException)
    {
        return $"RESULT open={Describe(error)} version=-1 rows=-1 prefix=unknown integrity={integrity} {await CopiesAsync(path).ConfigureAwait(false)}";
    }
}

// Backs up the committed state beside the database, restores that backup to a new database, and acknowledges each.
static async Task CopyAsync(DatabaseFile database, string path, FileStream ack)
{
    var version = database.Current.Version;
    var directory = Path.GetDirectoryName(path)!;
    var backup = Path.Combine(directory, $"{BackupPrefix}{version}.dbrx");
    await DatabaseBackup.WriteAsync(database.Current, backup, new(), CancellationToken.None).ConfigureAwait(false);
    await SendAsync(ack, $"BACKUP {version}").ConfigureAwait(false);
    await using (var source = File.OpenRead(backup))
    {
        await DatabaseRestore.RestoreAsync(source, Path.Combine(directory, $"{RestorePrefix}{version}.dbrx"), new(), CancellationToken.None).ConfigureAwait(false);
    }

    await SendAsync(ack, $"RESTORE {version}").ConfigureAwait(false);
}

// Verifies every published backup and restored copy; each must be complete at the version in its name.
static async Task<string> CopiesAsync(string path)
{
    var directory = Path.GetDirectoryName(path)!;
    var backups = new List<long>();
    var restores = new List<long>();
    var copies = "ok";
    foreach (var file in Directory.Exists(directory) ? Directory.GetFiles(directory, "*.dbrx") : [])
    {
        var name = Path.GetFileNameWithoutExtension(file);
        var backup = name.StartsWith(BackupPrefix, StringComparison.Ordinal);
        var expected = long.Parse(name[(name.IndexOf('-', StringComparison.Ordinal) + 1)..], CultureInfo.InvariantCulture);
        var verdict = await VerifyCopyAsync(file, expected).ConfigureAwait(false);
        if (verdict != "ok")
        {
            copies = $"{name}:{verdict}";
            continue;
        }

        (backup ? backups : restores).Add(expected);
    }

    return $"backups={Join(backups)} restores={Join(restores)} copies={copies}";
}

// Checks one standalone copy offline and requires the exact deterministic rows at its named version.
static async Task<string> VerifyCopyAsync(string file, long expected)
{
    try
    {
        var snapshot = await DatabaseIntegrity.CheckAsync(file, new(), CancellationToken.None).ConfigureAwait(false);
        var (_, prefix) = await VerifyRowsAsync(snapshot).ConfigureAwait(false);
        return snapshot.Version == expected && prefix == "ok" ? "ok" : $"version-{snapshot.Version}-{prefix}";
    }
    catch (Exception error) when (error is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException)
    {
        return Describe(error);
    }
}

// Formats sorted versions as one report token.
static string Join(List<long> versions) => versions.Count == 0 ? "-" : string.Join(',', versions.Order());

// Runs the offline integrity check.
static async Task<string> IntegrityAsync(string path)
{
    try
    {
        _ = await DatabaseIntegrity.CheckAsync(path, new(), CancellationToken.None).ConfigureAwait(false);
        return "ok";
    }
    catch (Exception error) when (error is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException)
    {
        return Describe(error);
    }
}

// Requires rows 1..n with exact contents at version n + 1.
static async Task<(long Rows, string Prefix)> VerifyRowsAsync(DatabaseSnapshot snapshot, string marker = "")
{
    long expected = 0;
    await foreach (var row in snapshot.QuerySql("SELECT id, payload FROM items ORDER BY id", CancellationToken.None).ConfigureAwait(false))
    {
        expected++;
        var id = Convert.ToInt64(row["id"], CultureInfo.InvariantCulture);
        if (id != expected || !string.Equals(row["payload"] as string, marker + Payload(id), StringComparison.Ordinal))
        {
            return (expected, $"bad-row-{id}");
        }
    }

    return snapshot.Version == expected + 1 ? (expected, "ok") : (expected, $"version-mismatch-{expected}");
}

// Writes one newline-terminated record to the host channel.
static async Task SendAsync(FileStream channel, string line)
{
    await channel.WriteAsync(Encoding.ASCII.GetBytes($"{line}\n")).ConfigureAwait(false);
    await channel.FlushAsync().ConfigureAwait(false);
}

// Derives exact row contents from the row number.
static string Payload(long id) => Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes($"r07:{id}")));

// Formats an exception without spaces for a single-token report field.
static string Describe(Exception error) => $"{error.GetType().Name}:{error.Message}".Replace(' ', '_');

// Parses a positive count.
static int Parse(string value) => int.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture);
