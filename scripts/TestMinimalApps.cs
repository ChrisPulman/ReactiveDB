#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:include DirectoryCleanup.cs

using System.Diagnostics;
using System.Runtime.CompilerServices;

if (args is not [("net10.0" or "net11.0") and var framework])
{
    throw new ArgumentException("Specify net10.0 or net11.0.");
}

var repository = GetRepository();

var feed = Directory.CreateTempSubdirectory("reactivedb-minimal-");

try
{
    await RunAsync("pack", Path.Combine(repository, "src", "ReactiveDB", "ReactiveDB.csproj"), "-c", "Release", "--no-build", "-warnaserror", "-o", feed.FullName);
    const string prefix = "ReactiveDB.";
    if (Directory.GetFiles(feed.FullName, $"{prefix}*.nupkg") is not [var package])
    {
        throw new InvalidDataException("Expected one locally built package.");
    }

    var version = Path.GetFileNameWithoutExtension(package)[prefix.Length..];
    foreach (var application in new[] { "MinimalScalar", "MinimalSearch" })
    {
        await RunAsync(
            "run",
            "--file",
            Path.Combine(repository, "scripts", "TestPackageConsumer.cs"),
            "--",
            framework,
            package,
            version,
            Path.Combine(repository, "samples", application));
    }
}
finally
{
    await ReactiveDB.Verification.DirectoryCleanup.DeleteAsync(feed);
}

static string GetRepository([CallerFilePath] string path = "") => Directory.GetParent(path)!.Parent!.FullName;

static async Task RunAsync(params string[] arguments)
{
    using var process = Process.Start(new ProcessStartInfo("dotnet", arguments) { UseShellExecute = false }) ?? throw new InvalidOperationException("Unable to start dotnet.");
    var status = await process.WaitForExitStatusAsync();
    if (status.Signal is not null || status.Canceled || status.ExitCode != 0)
    {
        throw new InvalidOperationException($"dotnet {arguments[0]} failed with status {status.ExitCode}.");
    }
}
