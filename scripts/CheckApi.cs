#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:include ApiBaselines.cs
#:include ApiPackage.cs
#:include DirectoryCleanup.cs
#:include ReleasePackages.cs

using System.Diagnostics;
using System.Runtime.CompilerServices;
using ReactiveDB.Verification;

const int ArgumentCount = 2;

const int InvalidInputExitCode = 2;

var released = args is ["--released", _];

var directories = args is ["--directories", _, _];

if (!released && !directories && (args.Length != ArgumentCount || string.IsNullOrWhiteSpace(args[0]) || string.IsNullOrWhiteSpace(args[1])))
{
    await Console.Error.WriteLineAsync(
        """
        Usage: dotnet run --file scripts/CheckApi.cs -- <baseline.nupkg> <candidate.nupkg>
               dotnet run --file scripts/CheckApi.cs -- --released <candidate-directory>
               dotnet run --file scripts/CheckApi.cs -- --directories <baseline-directory> <candidate-directory>
        """);
    return InvalidInputExitCode;
}

try
{
    if (directories)
    {
        return await CompareDirectoriesAsync(args[1], args[2]);
    }

    if (!released)
    {
        ValidatePair(args[0], args[1]);
        var restored = await RestoreAsync();
        return restored != 0 ? restored : await CompareAsync(args[0], args[1]);
    }

    var downloads = Directory.CreateTempSubdirectory("reactivedb-api-baselines-");
    try
    {
        await ApiBaselines.DownloadAsync(downloads.FullName);
        return await CompareDirectoriesAsync(downloads.FullName, args[1]);
    }
    finally
    {
        await DirectoryCleanup.DeleteAsync(downloads);
    }
}
catch (Exception exception) when (exception is IOException or InvalidDataException or ArgumentException or InvalidOperationException
    or HttpRequestException or System.Xml.XmlException or System.ComponentModel.Win32Exception)
{
    await Console.Error.WriteLineAsync(exception.Message);
    return InvalidInputExitCode;
}

// Compare every shipping package that has a baseline and name the packages that have none.
static async Task<int> CompareDirectoriesAsync(string baselines, string candidates)
{
    var pairs = new List<(string Baseline, string Candidate)>();
    var absent = new List<string>();
    foreach (var id in ReleasePackages.Ids)
    {
        var candidate = ApiPackage.Find(candidates, id) ?? throw new InvalidDataException($"Candidate package {id} is missing.");
        if (ApiPackage.Find(baselines, id) is not { } baseline)
        {
            absent.Add(id);
            continue;
        }

        ValidatePair(baseline, candidate);
        pairs.Add((baseline, candidate));
    }

    if (pairs.Count == 0)
    {
        throw new InvalidDataException("No shipping package has a baseline.");
    }

    var restored = await RestoreAsync();
    if (restored != 0)
    {
        return restored;
    }

    // The comparisons are independent. Each report is printed as one block.
    const int Parallelism = 4;
    var failures = 0;
    await Parallel.ForEachAsync(pairs, new ParallelOptions { MaxDegreeOfParallelism = Parallelism }, async (pair, token) =>
    {
        var (exitCode, report) = await CaptureAsync(pair.Baseline, pair.Candidate);
        _ = Interlocked.Add(ref failures, exitCode == 0 ? 0 : 1);
        await Console.Out.WriteLineAsync($"Compared {Path.GetFileName(pair.Candidate)} with {Path.GetFileName(pair.Baseline)}{Environment.NewLine}{report}".AsMemory(), token);
    });

    foreach (var id in absent)
    {
        await Console.Out.WriteLineAsync($"NO BASELINE: {id} has no released version. Its API was not compared.");
    }

    await Console.Out.WriteLineAsync($"{pairs.Count} packages compared, {failures} incompatible, {absent.Count} without a baseline.");
    return failures == 0 ? 0 : 1;
}

// Require two valid packages with one identity.
static void ValidatePair(string baseline, string candidate)
{
    if (!string.Equals(ApiPackage.Validate(Path.GetFullPath(baseline)), ApiPackage.Validate(Path.GetFullPath(candidate)), StringComparison.OrdinalIgnoreCase))
    {
        throw new InvalidDataException("Package IDs must match.");
    }
}

// Restore the pinned comparison tool.
static Task<int> RestoreAsync() =>
    RunAsync(GetRepository(), "tool", "restore", "--tool-manifest", Path.Combine(GetRepository(), ".config", "dotnet-tools.json"));

// Compare both framework contracts of one package.
static Task<int> CompareAsync(string baseline, string candidate) => RunAsync(GetRepository(), CompareArguments(baseline, candidate));

// Form the arguments of one comparison.
static string[] CompareArguments(string baseline, string candidate) =>
    ["tool", "run", "apicompat", "--", "package", Path.GetFullPath(candidate), "--baseline-package", Path.GetFullPath(baseline)];

// Compare one package and keep its diagnostics together.
static async Task<(int ExitCode, string Report)> CaptureAsync(string baseline, string candidate)
{
    var start = new ProcessStartInfo("dotnet", CompareArguments(baseline, candidate))
    {
        WorkingDirectory = GetRepository(),
        UseShellExecute = false,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
    };
    using var process = Process.Start(start) ?? throw new InvalidOperationException("Unable to start dotnet.");
    var output = process.StandardOutput.ReadToEndAsync();
    var error = process.StandardError.ReadToEndAsync();
    var status = await process.WaitForExitStatusAsync();
    return (status.Signal is not null || status.Canceled ? 1 : status.ExitCode, $"{await output}{await error}".Trim());
}

// Locate the repository independently of the invocation directory.
[MethodImpl(MethodImplOptions.AggressiveInlining)]
static string GetRepository([CallerFilePath] string source = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(source)!, ".."));

// Run the local tool without shell interpretation and preserve diagnostics.
static async Task<int> RunAsync(string directory, params string[] arguments)
{
    var start = new ProcessStartInfo("dotnet") { WorkingDirectory = directory, UseShellExecute = false };
    foreach (var argument in arguments)
    {
        start.ArgumentList.Add(argument);
    }

    using var process = Process.Start(start) ?? throw new InvalidOperationException("Unable to start dotnet.");
    var status = await process.WaitForExitStatusAsync();
    return status.Signal is not null || status.Canceled ? 1 : status.ExitCode;
}
