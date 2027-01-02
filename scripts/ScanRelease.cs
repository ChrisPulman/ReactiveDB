#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:include DirectoryCleanup.cs
#:include ReleaseScan.cs

using System.Diagnostics;
using System.Text;
using ReactiveDB.Verification;

const int usageError = 2;

if (!ReleaseScan.CanRun(OperatingSystem.IsWindows(), Environment.GetEnvironmentVariable("GITHUB_ACTIONS"), args))
{
    await Console.Error.WriteLineAsync("Only for disposable Windows runners with GITHUB_ACTIONS=true. Usage: dotnet run --file scripts/ScanRelease.cs -- <file or folder> [...]");
    return usageError;
}

var summary = new StringBuilder("### Microsoft Defender release scan\n\n");

try
{
    var paths = Array.ConvertAll(args, Path.GetFullPath);
    var scanner = new ReleaseScan(FindScanner(), RunAsync, Task.Delay);
    var versions = await scanner.PrepareAsync();
    _ = summary.AppendLine(versions).AppendLine();
    await scanner.ProveAsync(WriteTestFile);
    _ = summary.AppendLine("Cloud connection and EICAR detection verified.").AppendLine();
    foreach (var path in paths)
    {
        await scanner.ScanAsync(path);
        _ = summary.AppendLine($"- Clean: `{Path.GetFileName(path)}`");
    }

    return 0;
}
catch (Exception error)
{
    await Console.Error.WriteLineAsync(error.ToString());
    _ = summary.AppendLine("**Failed. Do not publish.** See the scan log for details.");
    return 1;
}
finally
{
    if (Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY") is { Length: > 0 } file)
    {
        await File.AppendAllTextAsync(file, summary.ToString());
    }
}

static string FindScanner()
{
    const string name = "MpCmdRun.exe";
    var platform = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Microsoft", "Windows Defender", "Platform");
    if (Directory.Exists(platform))
    {
        FileInfo? latest = null;
        foreach (var folder in Directory.EnumerateDirectories(platform))
        {
            var candidate = new FileInfo(Path.Combine(folder, name));
            if (candidate.Exists && (latest is null || candidate.LastWriteTimeUtc > latest.LastWriteTimeUtc))
            {
                latest = candidate;
            }
        }

        if (latest is not null)
        {
            return latest.FullName;
        }
    }

    var fallback = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Windows Defender", name);
    return File.Exists(fallback) ? fallback : throw new FileNotFoundException("Microsoft Defender scanner not found.", fallback);
}

static void WriteTestFile(string path)
{
    // Join at runtime so the compiled tool does not contain the test signature.
    string[] parts = [@"X5O!P%@AP[4\PZX54(P^)7CC)7}$", "EICAR-STANDARD-ANTIVIRUS-TEST-FILE!$H+H*"];
    File.WriteAllText(path, string.Concat(parts), Encoding.ASCII);
}

static async Task<(int Code, string Output)> RunAsync(string program, string[] arguments)
{
    const int timeoutMinutes = 10;
    var start = new ProcessStartInfo(program) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
    foreach (var argument in arguments)
    {
        start.ArgumentList.Add(argument);
    }

    using var process = Process.Start(start) ?? throw new InvalidOperationException($"Could not start {program}.");
    var output = process.StandardOutput.ReadToEndAsync();
    var errors = process.StandardError.ReadToEndAsync();
    var exit = process.WaitForExitStatusAsync();
    try
    {
        await Task.WhenAll(exit, output, errors).WaitAsync(TimeSpan.FromMinutes(timeoutMinutes));
    }
    catch (TimeoutException)
    {
        if (!process.HasExited)
        {
            process.Kill(entireProcessTree: true);
        }

        throw;
    }

    if (await exit is not { ExitCode: int code, Signal: null, Canceled: false })
    {
        throw new InvalidOperationException($"{program} terminated abnormally.");
    }

    return (code, $"{await output}\n{await errors}".Trim());
}
