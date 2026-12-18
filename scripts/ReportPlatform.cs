// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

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

var report = $"## Platform: {args[0]}\n\n```text\nOS: {RuntimeInformation.OSDescription}\n"
    + $"OS CPU: {RuntimeInformation.OSArchitecture}\nProcess CPU: {RuntimeInformation.ProcessArchitecture}\n"
    + $"RID: {RuntimeInformation.RuntimeIdentifier}\nRuntime: {RuntimeInformation.FrameworkDescription}\n"
    + $"Filesystem: {new DriveInfo(root).DriveFormat}\nCulture: {CultureInfo.CurrentCulture.Name}\nZone: {TimeZoneInfo.Local.Id}\n```\n";

await Console.Out.WriteAsync(report);

var summary = Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY");

if (!string.IsNullOrWhiteSpace(summary))
{
    await File.AppendAllTextAsync(summary, report);
}

if (os != expected.Item1 || RuntimeInformation.OSArchitecture != expected.Item2
    || RuntimeInformation.ProcessArchitecture != expected.Item2
    || !RuntimeInformation.RuntimeIdentifier.EndsWith($"-{expected.Item2.ToString().ToLowerInvariant()}", StringComparison.Ordinal))
{
    throw new InvalidOperationException("Native OS, CPU, process or RID mismatch.");
}
