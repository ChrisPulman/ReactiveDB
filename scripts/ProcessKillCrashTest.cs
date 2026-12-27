#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
#:project ../src/ReactiveDB/ReactiveDB.csproj
#:include ProcessKillCrashJson.cs
#:include ProcessKillCrashWorkload.cs
#:include ProcessKillCrashLedger.cs
#:include ProcessKillCrashChild.cs
#:include ../tests/ReactiveDB.PowerLoss/SeededSequence.cs
#:property IsAotCompatible=true
#:include DirectoryCleanup.cs

using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using ReactiveDB.Drills;
using ReactiveDB.PowerLoss;

// R07 process-kill crash test. A disposable child commits, checkpoints, backs up, restores, exports Parquet and saves a table
// snapshot, printing an acknowledgement after each call returns. The parent kills it at a seeded point, then requires every
// acknowledged result to be present and every published file to be complete. A process kill keeps the operating system page
// cache, so this proves crash consistency of the barrier paths, not power-loss durability.
const string DirectoryPrefix = "reactivedb-process-kill-";

const int UsageError = 2;

const int DefaultRounds = 40;

const int DefaultSeed = 326;

const int MaximumAcknowledgements = 12;

const int MaximumDelayMicroseconds = 20_000;

const int DeadlineSeconds = 120;

var deadline = TimeSpan.FromSeconds(DeadlineSeconds);

if (args is [ProcessKillCrashChild.Switch])
{
    if (Console.IsOutputRedirected && Path.GetFileName(Directory.GetCurrentDirectory()).StartsWith(DirectoryPrefix, StringComparison.Ordinal))
    {
        await ProcessKillCrashWorkload.RunAsync();
    }

    return UsageError;
}

var rounds = DefaultRounds;

var seed = DefaultSeed;

if (args is not ([] or [_, _])
    || (args is [var roundText, var seedText]
        && !(int.TryParse(roundText, NumberStyles.None, CultureInfo.InvariantCulture, out rounds)
            && int.TryParse(seedText, NumberStyles.None, CultureInfo.InvariantCulture, out seed)
            && rounds > 0)))
{
    await Console.Error.WriteLineAsync("Usage: dotnet run --file scripts/ProcessKillCrashTest.cs [-- <rounds> <seed>]");
    return UsageError;
}

var root = Directory.CreateTempSubdirectory(DirectoryPrefix);

var ledger = new ProcessKillCrashLedger(root.FullName);

var child = new ProcessKillCrashChild(root.FullName, ledger, deadline);

var killedAfter = new SortedDictionary<string, int>(StringComparer.Ordinal);

var passed = false;

try
{
    var sequence = new SeededSequence(seed);
    for (var round = 0; round < rounds; round++)
    {
        var last = await child.KillAsync(sequence.Next(1, MaximumAcknowledgements + 1), sequence.Next(0, MaximumDelayMicroseconds));
        killedAfter[last] = killedAfter.GetValueOrDefault(last) + 1;
        using var verify = new CancellationTokenSource(deadline);
        await ledger.VerifyAsync(round, verify.Token);
    }

    var platform = $"{RuntimeInformation.OSDescription}; {RuntimeInformation.FrameworkDescription}; {RuntimeInformation.ProcessArchitecture}";
    await Console.Out.WriteLineAsync($"{platform}; rounds {rounds}; seed {seed}");
    await Console.Out.WriteLineAsync($"acknowledged: {Describe(ledger.Counts)}");
    await Console.Out.WriteLineAsync($"last acknowledgement before kill: {Describe(killedAfter)}");
    await Console.Out.WriteLineAsync($"published backups and restored databases verified after the final kill: {ledger.VerifiedCopies}");
    await Console.Out.WriteLineAsync("PASS: after every kill, every acknowledged result was present and every published file was complete.");
    passed = true;
}
finally
{
    if (child.OwnsFiles || !passed)
    {
        await Console.Error.WriteLineAsync($"{(passed ? "Cannot confirm child exit and lease release" : "FAIL: kept for inspection")}; leaving directory: {root.FullName}");
    }
    else
    {
        await ReactiveDB.Verification.DirectoryCleanup.DeleteAsync(root);
    }
}

return 0;

// Formats counts as "KIND n, ...".
static string Describe(SortedDictionary<string, int> counts)
{
    var text = new StringBuilder();
    foreach (var (kind, count) in counts)
    {
        _ = text.Append(CultureInfo.InvariantCulture, $"{(text.Length == 0 ? string.Empty : ", ")}{kind} {count}");
    }

    return text.ToString();
}
