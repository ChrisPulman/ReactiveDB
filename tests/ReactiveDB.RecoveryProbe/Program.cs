// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

if (args.Length == 3 && args[1] == "cycles")
{
    await RunCycleAsync(args).ConfigureAwait(false);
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
