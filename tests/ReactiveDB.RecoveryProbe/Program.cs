// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;
using ReactiveDB.RecoveryProbe;

const int SecurityArgumentCount = 4;

const int EncryptedSecurityArgumentCount = SecurityArgumentCount + 1;

if (args.Length is SecurityArgumentCount or EncryptedSecurityArgumentCount && args[1] == "security")
{
    await SecurityRecoveryProbe.RunAsync(args[0], args[2], args[3] == "committed", args.Length == EncryptedSecurityArgumentCount).ConfigureAwait(false);
    return;
}

if (args.Length == 3 && args[1] == "cycles")
{
    await RunCycleAsync(args).ConfigureAwait(false);
    return;
}

if (args.Length == 3 && args[1] == "paged")
{
    await PagedRecoveryProbe.RunAsync(args[0], int.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture)).ConfigureAwait(false);
    return;
}

if (args.Length == 2 && args[1] == "rotate")
{
    await RotateUntilStoppedAsync(args[0]).ConfigureAwait(false);
    return;
}

await using var database = await DatabaseFile.OpenAsync(args[0], new(), CancellationToken.None).ConfigureAwait(false);

_ = await database.ExecuteSqlAsync("CREATE TABLE entries (id INTEGER PRIMARY KEY)", CancellationToken.None).ConfigureAwait(false);

_ = await database.ExecuteSqlAsync("INSERT INTO entries VALUES (1)", CancellationToken.None).ConfigureAwait(false);

_ = await database.WriteAsync(
    static async (transaction, token) =>
    {
        _ = await transaction.ExecuteSqlAsync("INSERT INTO entries VALUES (2)", token).ConfigureAwait(false);
        await Console.Out.WriteLineAsync("staged".AsMemory(), token).ConfigureAwait(false);
        _ = await Console.In.ReadLineAsync(token).ConfigureAwait(false);
    },
    CancellationToken.None).ConfigureAwait(false);

static async Task RotateUntilStoppedAsync(string path)
{
    // The parent terminates this process at an arbitrary step. A closed input also ends it, so that it cannot outlive the parent.
    const byte seed = 7;
    var key = new byte[DatabaseKeyRing.KeySize];
    Array.Fill(key, seed);
    using var ring = new DatabaseKeyRing("probe", key);
    var options = new DatabaseFileOptions { KeyProvider = ring };
    var rotated = await DatabaseFile.OpenAsync(path, new(), options, CancellationToken.None).ConfigureAwait(false);
    try
    {
        if (rotated.Current.Version == 0)
        {
            _ = await rotated.ExecuteSqlAsync("CREATE TABLE entries (id INTEGER)", CancellationToken.None).ConfigureAwait(false);
        }

        // The console reader blocks its caller even through the asynchronous method.
        var stopped = Task.Run(static () => _ = Console.In.ReadLine());
        while (!stopped.IsCompleted)
        {
            _ = await rotated.ExecuteSqlAsync("INSERT INTO entries VALUES (1)", CancellationToken.None).ConfigureAwait(false);
            await Console.Out.WriteLineAsync("acknowledged").ConfigureAwait(false);
            await rotated.RotateDataKeyAsync(CancellationToken.None).ConfigureAwait(false);
            await rotated.RotateWrappingKeyAsync(CancellationToken.None).ConfigureAwait(false);
        }
    }
    finally
    {
        await rotated.DisposeAsync().ConfigureAwait(false);
    }
}

static async Task RunCycleAsync(string[] args)
{
    var cycleDatabase = await DatabaseFile.OpenAsync(args[0], new(), CancellationToken.None).ConfigureAwait(false);
    try
    {
        const int checkpointInterval = 2;
        var cycle = int.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture);
        if (cycle == 1)
        {
            _ = await cycleDatabase.ExecuteSqlAsync("CREATE TABLE credits (id INTEGER PRIMARY KEY)", CancellationToken.None).ConfigureAwait(false);
            _ = await cycleDatabase.ExecuteSqlAsync("CREATE TABLE debits (id INTEGER PRIMARY KEY)", CancellationToken.None).ConfigureAwait(false);
        }

        _ = await cycleDatabase.WriteAsync(
        async (transaction, token) =>
        {
            _ = await transaction.ExecuteSqlAsync($"INSERT INTO credits VALUES ({cycle})", token).ConfigureAwait(false);
            _ = await transaction.ExecuteSqlAsync($"INSERT INTO debits VALUES ({cycle})", token).ConfigureAwait(false);
        },
        CancellationToken.None).ConfigureAwait(false);
        if (cycle % checkpointInterval == 0)
        {
            await cycleDatabase.CheckpointPagedAsync(CancellationToken.None).ConfigureAwait(false);
        }

        await Console.Out.WriteLineAsync("acknowledged").ConfigureAwait(false);
        _ = await cycleDatabase.WriteAsync(
        async (transaction, token) =>
        {
            _ = await transaction.ExecuteSqlAsync($"INSERT INTO credits VALUES ({-cycle})", token).ConfigureAwait(false);
            _ = await transaction.ExecuteSqlAsync($"INSERT INTO debits VALUES ({-cycle})", token).ConfigureAwait(false);
            await Console.Out.WriteLineAsync("staged".AsMemory(), token).ConfigureAwait(false);
            _ = await Console.In.ReadLineAsync(token).ConfigureAwait(false);
        },
        CancellationToken.None).ConfigureAwait(false);
    }
    finally
    {
        await cycleDatabase.DisposeAsync().ConfigureAwait(false);
    }
}
