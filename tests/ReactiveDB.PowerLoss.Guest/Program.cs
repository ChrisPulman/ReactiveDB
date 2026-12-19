// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using ReactiveDB;

// Guest workload for the R07 machine-interruption experiment. It runs inside a disposable virtual machine only.
//   run <database> <commits> <checkpoint-every> <ack-device>: commits rows and reports each acknowledgement to the host.
//   check <database>: recovers the database and prints one RESULT line describing the recovered state.
const int UsageError = 2;

const int RunArguments = 5;

const int CheckArguments = 2;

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

await Console.Error.WriteLineAsync("Usage: run <database> <commits> <checkpoint-every> <ack-device> | check <database>").ConfigureAwait(false);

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
    }

    await SendAsync(ack, "DONE").ConfigureAwait(false);
    await Task.Delay(Timeout.Infinite).ConfigureAwait(false);
}

// Recovers and verifies that the state is an exact prefix of the deterministic workload.
static async Task<string> CheckAsync(string path)
{
    if (!File.Exists(path) && !Directory.Exists($"{path}.wal"))
    {
        return "RESULT open=absent version=0 rows=-1 prefix=ok integrity=absent";
    }

    var integrity = await IntegrityAsync(path).ConfigureAwait(false);
    try
    {
        await using var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None).ConfigureAwait(false);
        var snapshot = database.Current;
        var (rows, prefix) = snapshot.Version == 0 ? (-1L, "ok") : await VerifyRowsAsync(snapshot).ConfigureAwait(false);
        return $"RESULT open=ok version={snapshot.Version} rows={rows} prefix={prefix} integrity={integrity}";
    }
    catch (Exception error) when (error is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException)
    {
        return $"RESULT open={Describe(error)} version=-1 rows=-1 prefix=unknown integrity={integrity}";
    }
}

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
static async Task<(long Rows, string Prefix)> VerifyRowsAsync(DatabaseSnapshot snapshot)
{
    long expected = 0;
    await foreach (var row in snapshot.QuerySql("SELECT id, payload FROM items ORDER BY id", CancellationToken.None).ConfigureAwait(false))
    {
        expected++;
        var id = Convert.ToInt64(row["id"], CultureInfo.InvariantCulture);
        if (id != expected || !string.Equals(row["payload"] as string, Payload(id), StringComparison.Ordinal))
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
