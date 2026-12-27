#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:project ../src/ReactiveDB/ReactiveDB.csproj
#:include AbruptWriterRecoveryJson.cs
#:include AbruptWriterRecoveryGate.cs
#:property IsAotCompatible=true
#:include DirectoryCleanup.cs

using System.Diagnostics;
using System.Globalization;
using ReactiveDB;
using ReactiveDB.Drills;

const string DirectoryPrefix = "reactivedb-abrupt-writer-";

const string DatabaseName = "drill.dbrx";

const string Acknowledge = "--writer-acknowledge";

const string Interrupt = "--writer-interrupt";

const string Serializing = "serializing-unacknowledged-row";

const int BaselineRow = 1;

const int CommittedRow = 2;

const int InterruptedRow = 3;

const int DeadlineSeconds = 30;

const int LeasePollMilliseconds = 20;

const int WindowsSharingViolation = unchecked((int)0x80070020);

const int UsageError = 2;

var deadline = TimeSpan.FromSeconds(DeadlineSeconds);

var items = new TableDefinition<int, int>("items", static row => row).WithColumn("id", static row => row);

var schema = new DatabaseSchema().Register(items, AbruptWriterRecoveryJson.Default.Int32Array);

if (args.Length != 0)
{
    if (args is [Acknowledge or Interrupt] && Console.IsOutputRedirected && Console.IsInputRedirected
        && Path.GetFileName(Directory.GetCurrentDirectory()).StartsWith(DirectoryPrefix, StringComparison.Ordinal)
        && File.Exists(DatabaseName))
    {
        await RunWriterAsync(args[0]);
        return UsageError;
    }

    await Console.Error.WriteLineAsync("Usage: dotnet run --file scripts/AbruptWriterRecovery.cs (no arguments)");
    return UsageError;
}

var root = Directory.CreateTempSubdirectory(DirectoryPrefix);

var writerOwnsFiles = false;

try
{
    var path = Path.Combine(root.FullName, DatabaseName);
    long baselineVersion;
    using (var setup = new CancellationTokenSource(deadline))
    {
        await using var database = await DatabaseFile.OpenAsync(path, schema, setup.Token);
        baselineVersion = await database.WriteAsync(
            async (transaction, token) => _ = await transaction.Create(items).InsertAsync([BaselineRow], token),
            setup.Token);
        await database.CheckpointAsync(setup.Token);
    }

    var signal = (await KillWriterAtSignalAsync(Acknowledge, root.FullName)).Split(' ');
    if (signal is not ["ack", var version]
        || !long.TryParse(version, NumberStyles.None, CultureInfo.InvariantCulture, out var acknowledgedVersion)
        || acknowledgedVersion <= baselineVersion)
    {
        throw new InvalidOperationException($"Unexpected acknowledgement: {string.Join(' ', signal)}");
    }

    await VerifyRecoveryAsync(path, acknowledgedVersion);
    await Console.Out.WriteLineAsync("PASS: abrupt exit after acknowledgement recovered the exact committed WAL version and rows.");

    if (await KillWriterAtSignalAsync(Interrupt, root.FullName) != Serializing)
    {
        throw new InvalidOperationException("The writer did not reach WAL serialization of the unacknowledged row.");
    }

    await VerifyRecoveryAsync(path, acknowledgedVersion);
    await Console.Out.WriteLineAsync("PASS: abrupt exit during pre-publication WAL serialization recovered only the prior acknowledged commit.");
}
finally
{
    if (writerOwnsFiles)
    {
        await Console.Error.WriteLineAsync($"Cannot confirm writer exit and lease release; leaving drill directory: {root.FullName}");
    }
    else
    {
        await ReactiveDB.Verification.DirectoryCleanup.DeleteAsync(root);
        await Console.Out.WriteLineAsync($"Removed drill directory: {root.FullName}");
    }
}

return 0;

async Task RunWriterAsync(string mode)
{
    await using var database = await DatabaseFile.OpenAsync(DatabaseName, schema, CancellationToken.None);
    if (mode == Acknowledge)
    {
        var version = await database.WriteAsync(
            async (transaction, token) => _ = await transaction.Open(items).InsertAsync([CommittedRow], token),
            CancellationToken.None);
        AbruptWriterRecoveryGate.SignalAndHold($"ack {version.ToString(CultureInfo.InvariantCulture)}");
    }

    AbruptWriterRecoveryGate.Arm(InterruptedRow, Serializing);
    _ = await database.WriteAsync(
        async (transaction, token) => _ = await transaction.Open(items).InsertAsync([InterruptedRow], token),
        CancellationToken.None);
    throw new InvalidOperationException("The unacknowledged row was journaled without reaching the serialization gate.");
}

async Task<string> KillWriterAtSignalAsync(string mode, string directory)
{
    var start = new ProcessStartInfo(Environment.ProcessPath ?? throw new InvalidOperationException("Cannot locate the drill executable."))
    {
        UseShellExecute = false,
        CreateNoWindow = true,
        RedirectStandardInput = true,
        RedirectStandardOutput = true,
        WorkingDirectory = directory,
    };
    if (string.Equals(Path.GetFileNameWithoutExtension(start.FileName), "dotnet", StringComparison.OrdinalIgnoreCase))
    {
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, $"{AppDomain.CurrentDomain.FriendlyName}.dll"));
    }

    start.ArgumentList.Add(mode);

    using var writer = Process.Start(start) ?? throw new InvalidOperationException("Cannot start the disposable writer.");
    writerOwnsFiles = true;
    try
    {
        var signal = await writer.StandardOutput.ReadLineAsync().WaitAsync(deadline);
        return signal ?? throw new InvalidOperationException($"The disposable writer exited before reaching the {mode} barrier.");
    }
    finally
    {
        if (!writer.HasExited)
        {
            writer.Kill();
        }

        using var exit = new CancellationTokenSource(deadline);
        await writer.WaitForExitAsync(exit.Token);
        await WaitForLeaseReleaseAsync(Path.Combine(directory, $"{DatabaseName}.lock"), exit.Token);
        writerOwnsFiles = false;
    }
}

async Task VerifyRecoveryAsync(string path, long expectedVersion)
{
    using var recovery = new CancellationTokenSource(deadline);
    var checkedSnapshot = await DatabaseIntegrity.CheckAsync(path, schema, recovery.Token);
    Require(checkedSnapshot, "Integrity check");
    await using var reopened = await DatabaseFile.OpenAsync(path, schema, recovery.Token);
    Require(reopened.Current, "Reopen");

    void Require(DatabaseSnapshot snapshot, string stage)
    {
        int[] rows = [.. snapshot.Open(items).Current.Rows.Keys.Order()];
        if (snapshot.Version != expectedVersion || rows is not [BaselineRow, CommittedRow])
        {
            throw new InvalidOperationException(
                $"{stage} recovered version {snapshot.Version} with rows [{string.Join(", ", rows)}]; expected version {expectedVersion} with rows [{BaselineRow}, {CommittedRow}].");
        }
    }
}

static async Task WaitForLeaseReleaseAsync(string lockPath, CancellationToken token)
{
    using var retry = new PeriodicTimer(TimeSpan.FromMilliseconds(LeasePollMilliseconds));
    while (true)
    {
        try
        {
            using var lease = File.OpenHandle(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            return;
        }
        catch (IOException error) when (OperatingSystem.IsWindows() && error.HResult == WindowsSharingViolation)
        {
            // Windows can signal process exit before the exclusive file handle becomes available.
            _ = await retry.WaitForNextTickAsync(token);
        }
    }
}
