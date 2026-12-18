// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

using System.Globalization;

using System.Runtime.InteropServices;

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

var root = Path.GetPathRoot(Environment.CurrentDirectory) ?? throw new InvalidOperationException("Missing workspace root.");

var report = new System.Text.StringBuilder($"## Platform: {args[0]}\n\n```text\nOS: {RuntimeInformation.OSDescription}\n"
    + $"OS CPU: {RuntimeInformation.OSArchitecture}\nProcess CPU: {RuntimeInformation.ProcessArchitecture}\n"
    + $"RID: {RuntimeInformation.RuntimeIdentifier}\nRuntime: {RuntimeInformation.FrameworkDescription}\n"
    + $"Filesystem: {new DriveInfo(root).DriveFormat}\nCulture: {CultureInfo.CurrentCulture.Name}\nZone: {TimeZoneInfo.Local.Id}\n"
    + $"libc: {DescribeLibc()}\n```\n");

foreach (var tool in new[] { "dotnet", "clang", "cmake" })
{
    var executable = OperatingSystem.IsWindows() ? $"{tool}.exe" : tool;

    var paths = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator);

    if (!Array.Exists(paths, path => File.Exists(Path.Combine(path, executable))))
    {
        _ = report.AppendLine($"{tool}: unavailable in PATH; Native AOT compilation remains required.");
        continue;
    }

    var start = new ProcessStartInfo(tool, tool == "dotnet" ? "--info" : "--version") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };

    using var process = Process.Start(start) ?? throw new InvalidOperationException($"Cannot start {tool}.");

    var output = process.StandardOutput.ReadToEndAsync();

    var error = process.StandardError.ReadToEndAsync();

    var status = await process.WaitForExitStatusAsync(CancellationToken.None);

    _ = report.Append($"\n### {tool}\n```text\n{await output}{await error}\n```\n");

    if (status.ExitCode != 0)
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

if (os != expected.Item1 || RuntimeInformation.OSArchitecture != expected.Item2
    || RuntimeInformation.ProcessArchitecture != expected.Item2
    || !RuntimeInformation.RuntimeIdentifier.EndsWith($"-{expected.Item2.ToString().ToLowerInvariant()}", StringComparison.Ordinal))
{
    throw new InvalidOperationException("Native OS, CPU, process or RID mismatch.");
}

// Records the observed C library; a hosted image does not establish a minimum supported version.
static string DescribeLibc()
{
    if (!OperatingSystem.IsLinux())
    {
        return "not applicable";
    }

    try
    {
        return $"glibc {Marshal.PtrToStringUTF8(GetGlibcVersion())}";
    }
    catch (EntryPointNotFoundException)
    {
        return "non-glibc; version unavailable";
    }
}

[DllImport("libc", EntryPoint = "gnu_get_libc_version")]
static extern IntPtr GetGlibcVersion();
