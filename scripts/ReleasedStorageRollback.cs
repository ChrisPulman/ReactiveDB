#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:project ../src/ReactiveDB/ReactiveDB.csproj
#:include ReleasedCatalogGate.cs
#:include ReleasedReaderSource.cs
#:include DirectoryCleanup.cs

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using ReactiveDB;
using ReactiveDB.Verification;
using Release = (string Version, string PackageHash, string CheckpointHash, string SegmentHash);

const int UsageError = 2;

const string CheckpointName = "items.dbrx";

const string SegmentName = "00000000000000000003.wal";

const string Rows = ";rows=1:checkpoint,2:journal";

// Supply the NuGet.org SHA-256 before capture, then pin the two hashes printed by --capture.
Release[] releases =
[
    ("0.1.0-alpha.1", string.Empty, string.Empty, string.Empty),
];

Release? selected = null;

if (args is ["--capture", var version, _])
{
    foreach (var release in releases)
    {
        if (release.Version != version)
        {
            continue;
        }

        selected = release;
        break;
    }
}

if (args.Length != 0 && selected is null)
{
    await Console.Error.WriteLineAsync("Usage: dotnet run --file scripts/ReleasedStorageRollback.cs -p:TargetFramework=<net10.0|net11.0> -- [--capture <released-version> <new-directory>]");
    return UsageError;
}

var framework = $"net{Environment.Version.Major}.0";

var fixtures = Path.Combine(GetRepository(), "tests", "ReactiveDB.Tests", "Fixtures", "LegacyR08");

var root = Directory.CreateTempSubdirectory("reactivedb-released-rollback-");

var cache = Path.Combine(root.FullName, "packages");

try
{
    if (selected is { } releaseToCapture)
    {
        await CaptureAsync(root.FullName, cache, framework, releaseToCapture, Path.GetFullPath(args[2]));
    }
    else
    {
        foreach (var release in releases)
        {
            var work = Directory.CreateDirectory(Path.Combine(root.FullName, release.Version)).FullName;
            await VerifyAsync(work, cache, framework, fixtures, release);
        }
    }

    return 0;
}
catch (InvalidOperationException error)
{
    await Console.Error.WriteLineAsync(error.Message);
    return 1;
}
finally
{
    await ReactiveDB.Verification.DirectoryCleanup.DeleteAsync(root);
}

static async Task VerifyAsync(string root, string cache, string framework, string fixtures, Release release)
{
    Require(release.CheckpointHash.Length != 0 && release.SegmentHash.Length != 0, $"Missing fixture SHA-256 pins for ReactiveDB {release.Version}.");
    var checkpoint = await PinnedAsync(Path.Combine(fixtures, $"{release.Version}.dbrx"), release.CheckpointHash);
    var segment = await PinnedAsync(Path.Combine(fixtures, $"{release.Version}.wal"), release.SegmentHash);
    var released = await PublishReleasedAsync(root, cache, framework, release);
    const string expected = $"version=3{Rows}";
    var rollback = await CopyPairAsync(root, "rollback", checkpoint, segment);
    await ExpectAsync(released, rollback, expected, "released package reads the preserved pair");
    await RequireUnchangedAsync(rollback, checkpoint, segment);

    foreach (var layout in new[] { "RDBPAGE1", "RDBRX003" })
    {
        var path = await CopyPairAsync(root, layout, checkpoint, segment);
        var paged = layout == "RDBPAGE1";
        await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            Require(await DescribeAsync(database.Current) == expected, "Current library recovered unexpected released state.");
            await RequireUnchangedAsync(path, checkpoint, segment);
            if (paged)
            {
                await database.CheckpointPagedAsync(CancellationToken.None);
            }
            else
            {
                await database.CheckpointFormat3Async(CancellationToken.None);
            }
        }

        var migrated = await File.ReadAllBytesAsync(path);
        Require(migrated.AsSpan().StartsWith(System.Text.Encoding.ASCII.GetBytes(layout)), $"Migration did not publish {layout}.");
        await RequireMigratedAsync(path, migrated);
        await ExpectAsync(released, path, expected, $"released package reads {layout}");
        await RequireMigratedAsync(path, migrated);
        await using (var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            Require(await DescribeAsync(reopened.Current) == expected, "Current library lost state after reopening the migrated checkpoint.");
        }

        await RequireMigratedAsync(path, migrated);
    }

    var gate = await CopyPairAsync(root, "catalog-gate", checkpoint, segment);
    await ReleasedCatalogGate.VerifyAsync(gate, async target => (await RunAsync(released, target)).Trim());
    await ExpectAsync(released, rollback, expected, "released package reopens the preserved rollback copy");
    await RequireUnchangedAsync(rollback, checkpoint, segment);
    await Console.Out.WriteLineAsync($"PASS: ReactiveDB {release.Version} on {framework} recovered the released rows and version and enforced the migration and catalog compatibility boundaries.");
}

static async Task CaptureAsync(string root, string cache, string framework, Release release, string destination)
{
    Require(!Directory.Exists(destination), $"Capture directory already exists: {destination}.");
    var reader = await PublishReleasedAsync(root, cache, framework, release);
    var path = Path.Combine(root, CheckpointName);
    var report = (await RunAsync(reader, path, "--write")).Trim();
    Require(report == $"version=3{Rows}", $"Unexpected capture report: {report}");
    var catalog = Path.Combine(root, "catalog.dbrx");
    var catalogReport = (await RunAsync(reader, catalog, "--catalog")).Trim();
    Require(catalogReport == "version=12;rows=1:checkpoint,10:journal", $"Unexpected catalog report: {catalogReport}");
    _ = Directory.CreateDirectory(destination);
    foreach (var (name, source) in new[]
    {
        ($"{release.Version}.dbrx", path),
        ($"{release.Version}.wal", Path.Combine($"{path}.wal", SegmentName)),
        ($"{release.Version}-catalog.dbrx", catalog),
        ($"{release.Version}-catalog.wal", Path.Combine($"{catalog}.wal", "00000000000000000012.wal")),
    })
    {
        var bytes = await File.ReadAllBytesAsync(source);
        await using var target = File.Open(Path.Combine(destination, name), FileMode.CreateNew);
        await target.WriteAsync(bytes);
        await Console.Out.WriteLineAsync($"{name} {bytes.Length} {Convert.ToHexString(SHA256.HashData(bytes))}");
    }

    await Console.Out.WriteLineAsync(report);
    await Console.Out.WriteLineAsync(catalogReport);
}

// Reads a fixture and requires its pinned SHA-256.
static async Task<byte[]> PinnedAsync(string path, string sha256)
{
    var bytes = await File.ReadAllBytesAsync(path);
    Require(Convert.ToHexString(SHA256.HashData(bytes)) == sha256, $"{Path.GetFileName(path)} does not match its pinned SHA-256.");
    return bytes;
}

// Restores the exact released package from nuget.org into an isolated cache and publishes a Native AOT reader.
static async Task<string> PublishReleasedAsync(string root, string cache, string framework, Release release)
{
    Require(release.PackageHash.Length != 0, $"Missing NuGet.org SHA-256 pin for ReactiveDB {release.Version}.");
    var consumer = Directory.CreateDirectory(Path.Combine(root, "consumer")).FullName;
    var output = Path.Combine(root, "native");
    var project = Path.Combine(consumer, "ReleasedReader.csproj");
    var config = Path.Combine(consumer, "NuGet.Config");
    await WriteConsumerAsync(consumer, project, config, framework, release);
    const string host = "dotnet";
    const string runtime = "--use-current-runtime";
    _ = await RunAsync(host, "restore", project, "--configfile", config, "--packages", cache, runtime);
    var installed = await File.ReadAllBytesAsync(Path.Combine(cache, "reactivedb", release.Version, $"reactivedb.{release.Version}.nupkg"));
    var packageHash = SHA256.HashData(installed);
    Require(CryptographicOperations.FixedTimeEquals(packageHash, Convert.FromHexString(release.PackageHash)), $"Restored ReactiveDB {release.Version} does not match its pinned SHA-256.");
    _ = await RunAsync(host, "publish", project, "--disable-build-servers", "--no-restore", "-c", "Release", runtime, "-o", output);
    return Path.Combine(output, OperatingSystem.IsWindows() ? "ReleasedReader.exe" : "ReleasedReader");
}

// Writes an isolated consumer that references only the pinned released package from nuget.org.
static async Task WriteConsumerAsync(string consumer, string project, string config, string framework, Release release)
{
    foreach (var blocker in new[] { "Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props" })
    {
        await File.WriteAllTextAsync(Path.Combine(consumer, blocker), "<Project />");
    }

    await File.WriteAllTextAsync(project, $"""
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup>
            <TargetFramework>{framework}</TargetFramework>
            <OutputType>Exe</OutputType>
            <PublishAot>true</PublishAot>
            <ImplicitUsings>enable</ImplicitUsings>
            <Nullable>enable</Nullable>
            <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
          </PropertyGroup>
          <ItemGroup>
            <PackageReference Include="ReactiveDB" Version="[{release.Version}]" />
          </ItemGroup>
        </Project>
        """);
    await File.WriteAllTextAsync(config, """
        <configuration>
          <packageSources>
            <clear />
            <add key="nuget" value="https://api.nuget.org/v3/index.json" />
          </packageSources>
        </configuration>
        """);
    await ReleasedReaderSource.WriteAsync(consumer);
}

// Runs a separate process and requires a zero exit code.
static async Task<string> RunAsync(string executable, params string[] arguments)
{
    var start = new ProcessStartInfo(executable) { UseShellExecute = false, RedirectStandardOutput = true };
    start.Environment["MSBUILDDISABLENODEREUSE"] = "1";
    foreach (var argument in arguments)
    {
        start.ArgumentList.Add(argument);
    }

    using var process = Process.Start(start) ?? throw new InvalidOperationException($"Unable to start {executable}.");
    var output = await process.StandardOutput.ReadToEndAsync();
#if NET11_0_OR_GREATER
    var status = await process.WaitForExitStatusAsync();
    var failed = status.Signal is not null || status.Canceled || status.ExitCode != 0;
#else
    await process.WaitForExitAsync();
    var status = process.ExitCode;
    var failed = status != 0;
#endif
    if (failed)
    {
        await Console.Out.WriteLineAsync(output);
        throw new InvalidOperationException($"{Path.GetFileName(executable)} {string.Join(' ', arguments)} failed with status {status}.");
    }

    return output;
}

// Writes an isolated checkpoint and journal pair.
static async Task<string> CopyPairAsync(string root, string name, byte[] checkpoint, byte[] segment)
{
    var path = Path.Combine(root, name, CheckpointName);
    _ = Directory.CreateDirectory($"{path}.wal");
    await File.WriteAllBytesAsync(path, checkpoint);
    await File.WriteAllBytesAsync(Path.Combine($"{path}.wal", SegmentName), segment);
    return path;
}

// Runs the released reader in a separate process and requires its exact report.
static async Task ExpectAsync(string reader, string path, string expected, string description)
{
    var report = (await RunAsync(reader, path)).Trim();
    Require(report == expected, $"Expected '{expected}' but the released package reported '{report}'.");
    await Console.Out.WriteLineAsync($"PASS: {description}: {report}");
}

// Requires an unchanged released pair with no staged or additional journal files.
static async Task RequireUnchangedAsync(string path, byte[] checkpoint, byte[] segment)
{
    var segmentPath = Path.Combine($"{path}.wal", SegmentName);
    var currentCheckpoint = await File.ReadAllBytesAsync(path);
    var currentSegment = await File.ReadAllBytesAsync(segmentPath);
    Require(currentCheckpoint.AsSpan().SequenceEqual(checkpoint), $"{path} was rewritten.");
    Require(currentSegment.AsSpan().SequenceEqual(segment), $"{segmentPath} was rewritten.");
    Require(Directory.GetFiles($"{path}.wal") is [var only] && only == segmentPath, $"{path}.wal gained files.");
    Require(Directory.GetFiles(Path.GetDirectoryName(path)!, "*.tmp").Length == 0, "A staged file remained.");
}

// Requires the exact paged image with an empty journal and no staged file.
static async Task RequireMigratedAsync(string path, byte[] migrated)
{
    var current = await File.ReadAllBytesAsync(path);
    Require(current.AsSpan().SequenceEqual(migrated), $"{path} was rewritten after migration.");
    Require(Directory.GetFiles($"{path}.wal").Length == 0, "The migrated journal is not empty.");
    Require(Directory.GetFiles(Path.GetDirectoryName(path)!, "*.tmp").Length == 0, "A staged file remained.");
}

// Formats the complete logical state written by the released package.
static async Task<string> DescribeAsync(DatabaseSnapshot snapshot)
{
    var rows = new List<string>();
    await foreach (var row in snapshot.QuerySql("SELECT id, name FROM items ORDER BY id", CancellationToken.None))
    {
        rows.Add($"{row["id"]}:{row["name"]}");
    }

    return $"version={snapshot.Version};rows={string.Join(',', rows)}";
}

// Throws on a failed acceptance condition.
static void Require(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}

static string GetRepository([CallerFilePath] string path = "") =>
    Directory.GetParent(path)!.Parent!.FullName;
