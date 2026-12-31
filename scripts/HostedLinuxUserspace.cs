#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:property PublishAot=false

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Xml.Linq;

const string OpenWrt = "https://downloads.openwrt.org/releases/24.10.5/";

const string Docker = "docker";

const string Image = "reactivedb-userspace";

var pi = args switch
{
    ["linux-arm64"] => true,
    ["linux-musl-x64"] => false,
    _ => throw new ArgumentException("Expected linux-arm64 or linux-musl-x64."),
};

var kernelArchitecture = pi ? "aarch64" : "x86_64";

var arch = pi ? "arm64" : "x64";

var dockerArch = pi ? "arm64" : "amd64";

var results = Path.GetFullPath("artifacts/platform");

var payload = Path.GetFullPath("artifacts/payload");

var work = Directory.CreateDirectory(Path.Combine("artifacts", Path.GetRandomFileName()));

Directory.SetCurrentDirectory(work.FullName);

Log(pi ? "Raspberry Pi OS userspace on a hosted Arm64 kernel" : "OpenWrt userspace on a hosted x64 kernel");

Log($"Self-contained {args[0]}, invariant globalization, no system emulation");

if (!OperatingSystem.IsLinux() || !Environment.Is64BitProcess
    || RuntimeInformation.OSArchitecture != RuntimeInformation.ProcessArchitecture
    || RuntimeInformation.ProcessArchitecture != (pi ? Architecture.Arm64 : Architecture.X64)
    || Run("uname", "-m") != kernelArchitecture)
{
    throw new InvalidOperationException("Unexpected runner architecture.");
}

if (pi)
{
    Download(
        "https://downloads.raspberrypi.com/raspios_lite_arm64/images/raspios_lite_arm64-2025-05-13/2025-05-13-raspios-bookworm-arm64-lite.img.xz",
        "62d025b9bc7ca0e1facfec74ae56ac13978b6745c58177f081d39fbb8041ed45",
        "pi.img.xz");
    _ = Run("xz", "-d", "pi.img.xz");
    _ = Directory.CreateDirectory("root");

    // Partition 2 of this exact image starts at sector 1064960 (512-byte sectors).
    _ = Run("sudo", "mount", "-t", "ext4", "-o", "loop,ro,noload,offset=545259520", "pi.img", "root");
    try
    {
        _ = Run("bash", "-o", "pipefail", "-c", $"sudo tar --numeric-owner -C root -cf - . | docker import - {Image}");
    }
    finally
    {
        _ = Run("sudo", "umount", "root");
    }
}
else
{
    Download(
        $"{OpenWrt}targets/x86/64/openwrt-24.10.5-x86-64-rootfs.tar.gz",
        "fb3245bce37575f1fc9cc467909c37c5b12e49bf7993a34cd19893511bccf40e",
        "root.tar.gz");
    _ = Run(Docker, "import", "root.tar.gz", Image);
    Download(
        $"{OpenWrt}targets/x86/64/packages/libstdcpp6_13.3.0-r4_x86_64.ipk",
        "66946f66a2acb12e5754b2e5920100ac922f4927a53f03bf4b35765c5a05d4f6",
        "cpp.ipk");
    Download(
        $"{OpenWrt}packages/x86_64/base/libopenssl3_3.0.22-r1_x86_64.ipk",
        "65aeef2eb0653ba77385d822866cd054b96d4bacfcb392c38773eac39aad49cc",
        "ssl.ipk");
    _ = Directory.CreateDirectory("libs");
    foreach (var package in new[] { "cpp.ipk", "ssl.ipk" })
    {
        _ = Run("bash", "-o", "pipefail", "-c", $"tar -xOf {package} ./data.tar.gz | tar -xz -C libs ./usr/lib");
    }

    Directory.Move("libs/usr/lib", Path.Combine(payload, "native"));
}

if (Run(Docker, "image", "inspect", "--format", "{{.Architecture}}", Image) != dockerArch)
{
    throw new InvalidOperationException("Wrong imported image architecture.");
}

var identity = pi ? """
    grep -Fx 'ID=debian' /etc/os-release
    grep -Fx 'VERSION_ID="12"' /etc/os-release
    cat /etc/rpi-issue
    grep '^Raspberry Pi reference 2025-05-13' /etc/rpi-issue
    test "$(dpkg --print-architecture)" = arm64
    getconf GNU_LIBC_VERSION
    """ : """
    grep -Fx 'ID="openwrt"' /etc/os-release
    grep -Fx 'VERSION_ID="24.10.5"' /etc/os-release
    grep -Fx 'OPENWRT_BOARD="x86/64"' /etc/os-release
    grep -Fx 'OPENWRT_ARCH="x86_64"' /etc/os-release
    /lib/ld-musl-x86_64.so.1 2>&1 | grep -F 'Version 1.2.5'
    """;

var output = Run(
    Docker,
    "run",
    "--rm",
    "--pull=never",
    "--network=none",
    "--user",
    $"{Run("id", "-u")}:{Run("id", "-g")}",
    "-v",
    $"{payload}:/payload:ro",
    "-v",
    $"{results}:/results",
    "-e",
    "HOME=/tmp",
    "-e",
    "LD_LIBRARY_PATH=/payload/native",
    "-e",
    "DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1",
    "-e",
    "REACTIVEDB_EXPECT_OS=linux",
    "-e",
    $"REACTIVEDB_EXPECT_ARCH={arch}",
    Image,
    "/bin/sh",
    "-ec",
    $"""
        cat /etc/os-release
        uname -a
        test "$(uname -m)" = {kernelArchitecture}
        {identity}
        df -T /tmp
        ldd /payload/engine/PlatformEngine
        /payload/engine/PlatformEngine --minimum-expected-tests 4 --report-trx --results-directory /results
        /payload/recovery/AbruptWriterRecovery
        """);

var reports = Directory.GetFiles(results, "*.trx");

if (reports is not [var report])
{
    throw new InvalidDataException("Expected a single test report.");
}

XNamespace ns = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010";

HashSet<string> required = [
    "Host_MatchesNative64BitTarget",
    "Host_MatchesHardwareProfile",
    "DatabaseFile_CommitAndCheckpoint_RecoverReactiveRows",
    "GeneratedCustomRow_SurvivesCheckpoint",
];

foreach (var test in XDocument.Load(report).Descendants(ns + "UnitTestResult"))
{
    var name = (string?)test.Attribute("testName") ?? throw new InvalidDataException("Unnamed result.");
    if ((string?)test.Attribute("outcome") != "Passed")
    {
        throw new InvalidDataException($"Test did not pass: {name}.");
    }

    _ = required.Remove(name);
}

if (required.Count != 0
    || !output.Contains($"{args[0]} | .NET 11.", StringComparison.Ordinal)
    || !output.Contains("PASS: abrupt exit after acknowledgement", StringComparison.Ordinal)
    || !output.Contains("PASS: abrupt exit during pre-publication", StringComparison.Ordinal))
{
    throw new InvalidOperationException("Incomplete or unexpected engine and recovery evidence.");
}

static void Download(string url, string expected, string file)
{
    Log(url);
    _ = Run("curl", "--fail", "--location", "--silent", "--show-error", "--retry", "3", "--output", file, url);
    using var stream = File.OpenRead(file);
    var actual = Convert.ToHexStringLower(SHA256.HashData(stream));
    Log($"SHA-256 {actual}");
    if (actual != expected)
    {
        throw new InvalidDataException($"Checksum mismatch for {file}.");
    }
}

static string Run(string command, params string[] arguments)
{
    var start = new ProcessStartInfo(command) { RedirectStandardOutput = true };
    foreach (var argument in arguments)
    {
        start.ArgumentList.Add(argument);
    }

    using var process = Process.Start(start) ?? throw new InvalidOperationException(command);
    var output = new System.Text.StringBuilder();
    while (process.StandardOutput.ReadLine() is { } line)
    {
        Log(line);
        _ = output.AppendLine(line);
    }

    var status = process.WaitForExitStatus();
    return status is { ExitCode: 0, Signal: null, Canceled: false } ? output.ToString().Trim() : throw new InvalidOperationException($"{command} failed: {status}.");
}

static void Log(string message)
{
    var writer = Console.Out;
    writer.WriteLine(message);
    writer.Flush();
}
