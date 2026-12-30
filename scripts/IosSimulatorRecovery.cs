#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

const string BundleId = "org.reactivedb.mobileengine";

const int TimeoutMinutes = 10;

const int UsageError = 2;

var timeout = TimeSpan.FromMinutes(TimeoutMinutes);

if (args is not ["iPhone" or "iPad", var bundle])
{
    await Console.Error.WriteLineAsync("Usage: dotnet run --file scripts/IosSimulatorRecovery.cs -- iPhone|iPad <MobileEngine.app>");
    return UsageError;
}

using var inventory = JsonDocument.Parse(await SimctlAsync("list", "devices", "available", "--json"));

var requestedRuntime = Environment.GetEnvironmentVariable("REACTIVEDB_IOS_SIMULATOR_RUNTIME");

var (runtime, simulatorName, type) = SelectDevice(inventory.RootElement.GetProperty("devices"), args[0], requestedRuntime);

var simulator = (await SimctlAsync("create", $"ReactiveDB {simulatorName} {Guid.NewGuid():N}", type, runtime)).Trim();

await Console.Out.WriteLineAsync($"Simulator: {simulatorName}, {runtime}, {simulator}");

try
{
    _ = await SimctlAsync("bootstatus", simulator, "-b");
    _ = await SimctlAsync("install", simulator, Path.GetFullPath(bundle));
    _ = await LaunchAsync("first open", lifetime: false, minimumRestored: 0);
    var committed = await LaunchAsync("reopen and write", lifetime: true, minimumRestored: 0);
    _ = await LaunchAsync("recover and write", lifetime: true, minimumRestored: committed);
    await Console.Out.WriteLineAsync($"PASS: {simulatorName} preserved the last observed commit {committed} through SIGKILL.");
}
finally
{
    _ = await SimctlAsync("delete", simulator);
}

return 0;

async Task<long> LaunchAsync(string phase, bool lifetime, long minimumRestored)
{
    using var deadline = new CancellationTokenSource(timeout);
    string[] arguments = ["launch", "--console-pty", simulator, BundleId, .. lifetime ? new[] { "--lifetime" } : Array.Empty<string>()];
    using var launch = StartSimctl(arguments);
    var errors = launch.StandardError.ReadToEndAsync(deadline.Token);
    try
    {
        var (pid, committed) = await ReadEvidenceAsync(launch.StandardOutput, phase, lifetime, minimumRestored, deadline.Token);
        if (lifetime)
        {
            using var app = Process.GetProcessById(pid);
            app.Kill();
            await app.WaitForExitAsync(deadline.Token);
            await Console.Out.WriteLineAsync($"PASS: process {pid} ended by SIGKILL after COMMITTED {committed}.");
        }
        else
        {
            _ = await SimctlAsync("terminate", simulator, BundleId);
        }

        await launch.WaitForExitAsync(deadline.Token);
        return committed;
    }
    catch (Exception failure) when (launch.HasExited && !deadline.IsCancellationRequested)
    {
        throw new InvalidOperationException($"Simulator console ended during {phase}. {await errors}", failure);
    }
    finally
    {
        if (!launch.HasExited)
        {
            launch.Kill(entireProcessTree: true);
            using var cleanup = new CancellationTokenSource(timeout);
            await launch.WaitForExitAsync(cleanup.Token);
        }
    }
}

static (string Runtime, string Name, string Type) SelectDevice(JsonElement runtimes, string family, string? requestedRuntime)
{
    foreach (var runtime in runtimes.EnumerateObject())
    {
        if (!runtime.Name.Contains(".iOS-", StringComparison.Ordinal)
            || (requestedRuntime is not null && runtime.Name != requestedRuntime))
        {
            continue;
        }

        foreach (var device in runtime.Value.EnumerateArray())
        {
            var name = device.GetProperty("name").GetString()!;
            if (name.StartsWith(family, StringComparison.Ordinal))
            {
                return (runtime.Name, name, device.GetProperty("deviceTypeIdentifier").GetString()!);
            }
        }
    }

    throw new InvalidOperationException($"No {family} simulator was found for runtime {requestedRuntime ?? "iOS"}.");
}

static async Task<(int Pid, long Committed)> ReadEvidenceAsync(StreamReader output, string phase, bool lifetime, long minimumRestored, CancellationToken token)
{
    var pid = 0;
    long? restored = null;
    var passed = false;
    while (await output.ReadLineAsync(token) is { } entry)
    {
        await Console.Out.WriteLineAsync($"[{phase}] {entry}".AsMemory(), token);
        var line = ReadMessage(entry);
        if (line.StartsWith("FAIL:", StringComparison.Ordinal))
        {
            throw new InvalidOperationException(line);
        }

        passed |= line.StartsWith("PASS: push, checkpoint and reopen;", StringComparison.Ordinal);
        pid = checked((int)(ReadNumber(line, "PROCESS ") ?? pid));
        restored ??= ReadNumber(line, "RESTORED ");
        var committed = ReadNumber(line, "COMMITTED ");
        ValidateRestore(restored, minimumRestored);
        if (passed && (!lifetime || HasCommit(pid, restored, committed, minimumRestored)))
        {
            return (pid, committed ?? 0);
        }
    }

    throw new InvalidOperationException($"Simulator console ended before {phase} passed.");
}

static void ValidateRestore(long? restored, long minimumRestored)
{
    if (restored is { } actual && (actual < minimumRestored || (minimumRestored == 0 && actual != 0)))
    {
        throw new InvalidOperationException($"Unexpected RESTORED {actual}, with minimum {minimumRestored} and an empty first lifetime.");
    }
}

static bool HasCommit(int pid, long? restored, long? committed, long minimumRestored)
{
    const int FirstLaunchCommits = 3;
    return pid > 0 && committed - restored >= (minimumRestored == 0 ? FirstLaunchCommits : 1);
}

// iOS writes the time, the application and its process in front of each message, such as "2026-12-30 13:15:16.538 MobileEngine[15630:48158] PROCESS 15630".
static string ReadMessage(string entry)
{
    const string End = "] ";
    var application = entry.IndexOf(" MobileEngine[", StringComparison.Ordinal);
    var end = application < 0 ? -1 : entry.IndexOf(End, application, StringComparison.Ordinal);
    return end < 0 ? entry : entry[(end + End.Length)..];
}

static long? ReadNumber(string line, string prefix) =>
    line.StartsWith(prefix, StringComparison.Ordinal)
        && long.TryParse(line.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var value)
        ? value
        : null;

async Task<string> SimctlAsync(params string[] arguments)
{
    using var process = StartSimctl(arguments);
    using var deadline = new CancellationTokenSource(timeout);
    var stdout = process.StandardOutput.ReadToEndAsync(deadline.Token);
    var stderr = process.StandardError.ReadToEndAsync(deadline.Token);
    try
    {
        var status = await process.WaitForExitStatusAsync(deadline.Token);
        var output = await stdout;
        var errors = await stderr;
        if (status is not { ExitCode: 0, Signal: null, Canceled: false })
        {
            throw new InvalidOperationException($"simctl {string.Join(' ', arguments)} exited {status}: {errors}{output}");
        }

        return output;
    }
    finally
    {
        if (!process.HasExited)
        {
            process.Kill(entireProcessTree: true);
            using var cleanup = new CancellationTokenSource(timeout);
            await process.WaitForExitAsync(cleanup.Token);
        }
    }
}

static Process StartSimctl(string[] arguments)
{
    var start = new ProcessStartInfo("xcrun") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
    start.ArgumentList.Add("simctl");
    foreach (var argument in arguments)
    {
        start.ArgumentList.Add(argument);
    }

    return Process.Start(start) ?? throw new InvalidOperationException("Could not start xcrun.");
}
