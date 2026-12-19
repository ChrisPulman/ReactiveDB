#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:include HostedPlatformRelease.cs

using System.Diagnostics;

using System.Globalization;

using System.Runtime.InteropServices;

using System.Runtime.Versioning;

using Microsoft.Win32;

using ReactiveDB.Verification;

if (args.Length != 1 || string.IsNullOrWhiteSpace(args[0]))
{
    throw new ArgumentException("Supply one runner label.");
}

const string linux = "linux";

const string windows = "win";

const string mac = "osx";

var expected = args[0] switch
{
    "ubuntu-latest" => (linux, Architecture.X64),
    "windows-latest" => (windows, Architecture.X64),
    "macos-latest" => (mac, Architecture.Arm64),
    "ubuntu-26.04-arm" => (linux, Architecture.Arm64),
    "windows-11-vs2026-arm" => (windows, Architecture.Arm64),
    "macos-26-intel" => (mac, Architecture.X64),
    _ => throw new ArgumentException("Unsupported runner label."),
};

var os = "unknown";

if (OperatingSystem.IsWindows())
{
    os = windows;
}

if (OperatingSystem.IsLinux())
{
    os = linux;
}

if (OperatingSystem.IsMacOS())
{
    os = mac;
}

var release = (os, expected.Item1) switch
{
    (linux, linux) => HostedPlatformRelease.VerifyUbuntu(await File.ReadAllLinesAsync("/etc/os-release")),
    (mac, mac) => HostedPlatformRelease.VerifyMacOS(await ReadMacProductVersionAsync()),
    (windows, windows) when OperatingSystem.IsWindows() => HostedPlatformRelease.VerifyWindows(expected.Item2 == Architecture.X64, ReadWindowsInstallationType(), Environment.OSVersion.Version.Build),
    _ => null,
};

var root = Path.GetPathRoot(Environment.CurrentDirectory) ?? throw new InvalidOperationException("Missing workspace root.");

var report = new System.Text.StringBuilder($"## Platform: {args[0]}\n\n```text\nOS: {RuntimeInformation.OSDescription}\n"
    + (release is null ? string.Empty : $"OS release: {release}\n")
    + $"OS CPU: {RuntimeInformation.OSArchitecture}\nProcess CPU: {RuntimeInformation.ProcessArchitecture}\n"
    + $"RID: {RuntimeInformation.RuntimeIdentifier}\nRuntime: {RuntimeInformation.FrameworkDescription}\n"
    + $"Filesystem: {new DriveInfo(root).DriveFormat}\nCulture: {CultureInfo.CurrentCulture.Name}\nZone: {TimeZoneInfo.Local.Id}\n```\n");

// On Linux, ldd reports the observed C library; a hosted image does not establish a minimum supported version.
const string libc = "ldd";

string[] toolchain = ["dotnet", "clang", "cmake"];

var tools = OperatingSystem.IsLinux() ? [.. toolchain, libc] : toolchain;

foreach (var tool in tools)
{
    var executable = OperatingSystem.IsWindows() ? $"{tool}.exe" : tool;

    var paths = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator);

    if (!Array.Exists(paths, path => File.Exists(Path.Combine(path, executable))))
    {
        _ = report.AppendLine(tool == libc ? $"{tool}: unavailable in PATH; C library version not recorded." : $"{tool}: unavailable in PATH; Native AOT compilation remains required.");
        continue;
    }

    var start = new ProcessStartInfo(tool, tool == "dotnet" ? "--info" : "--version") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };

    using var process = Process.Start(start) ?? throw new InvalidOperationException($"Cannot start {tool}.");

    var output = process.StandardOutput.ReadToEndAsync();

    var error = process.StandardError.ReadToEndAsync();

    var status = await process.WaitForExitStatusAsync(CancellationToken.None);

    _ = report.Append($"\n### {tool}\n```text\n{await output}{await error}\n```\n");

    // musl's ldd prints its version but exits non-zero for --version.
    if (status.ExitCode != 0 && tool != libc)
    {
        throw new InvalidOperationException($"{tool} failed with exit {status.ExitCode}: {await error}");
    }
}

await Console.Out.WriteAsync(report.ToString());

var summary = Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY");

if (!string.IsNullOrWhiteSpace(summary))
{
    await File.AppendAllTextAsync(summary, report.ToString());
}

var expectedRid = $"{expected.Item1}-{expected.Item2.ToString().ToLowerInvariant()}";

if (os != expected.Item1 || RuntimeInformation.OSArchitecture != expected.Item2
    || RuntimeInformation.ProcessArchitecture != expected.Item2
    || !string.Equals(RuntimeInformation.RuntimeIdentifier, expectedRid, StringComparison.Ordinal))
{
    throw new InvalidOperationException($"Native OS, CPU, process or RID mismatch. Expected {expectedRid}.");
}

static async Task<string> ReadMacProductVersionAsync()
{
    const string tool = "/usr/bin/sw_vers";
    var start = new ProcessStartInfo(tool, "-productVersion") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
    using var process = Process.Start(start) ?? throw new InvalidOperationException($"Cannot start {tool}.");
    var output = process.StandardOutput.ReadToEndAsync();
    var error = process.StandardError.ReadToEndAsync();
    var status = await process.WaitForExitStatusAsync(CancellationToken.None);
    if (status.ExitCode != 0)
    {
        throw new InvalidOperationException($"{tool} failed with exit {status.ExitCode}: {await error}");
    }

    return (await output).Trim();
}

[SupportedOSPlatform("windows")]
static string? ReadWindowsInstallationType()
{
    // Microsoft documents this value for distinguishing Server Core; reading it does not require elevation.
    using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
    return key?.GetValue("InstallationType") as string;
}
