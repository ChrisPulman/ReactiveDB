#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:project ../src/ReactiveDB/ReactiveDB.csproj
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using ReactiveDB;

const int UsageError = 2;

const string ReleasedVersion = "0.0.1-alpha.1";

const string PackageSha256 = "B80212BEFD46C24C47E4AE732BF8D4A1C384C1F9424445D49FE20460F564E711";

const string CheckpointName = "alpha1.dbrx";

const string SegmentName = "00000000000000000003.wal";

const string Expected = "version=3;rows=1:checkpoint,2:journal";

if (args.Length != 0)
{
    await Console.Error.WriteLineAsync("Usage: dotnet run --file scripts/ReleasedStorageRollback.cs -p:TargetFramework=<net10.0|net11.0> (no arguments)");
    return UsageError;
}

var framework = $"net{Environment.Version.Major}.0";

var fixtures = Path.Combine(GetRepository(), "tests", "ReactiveDB.Tests", "Fixtures", "LegacyR08");

var root = Directory.CreateTempSubdirectory("reactivedb-released-rollback-");

try
{
    var checkpoint = await PinnedAsync(Path.Combine(fixtures, CheckpointName), "219B6528DF1832282411D9B7C2B6A0FD890E4CC16D9B8A60AB329B117C2CD7FD");
    var segment = await PinnedAsync(Path.Combine(fixtures, SegmentName), "10C7B55CC9FC4E58FBDAFB2045A676AC4F71671627B070A5BB1ABC9219954188");
    var released = await PublishReleasedAsync(root.FullName, framework);

    // 1. The released package reads its own files from a fresh copy without rewriting them.
    var before = await CopyPairAsync(root.FullName, "before", checkpoint, segment);
    await ExpectAsync(released, before, Expected, "released package reads its own fresh copy");
    await RequireUnchangedAsync(before, checkpoint, segment);

    // 2. Preserve the untouched pair as the rollback route, then migrate a separate copy with the current library.
    var rollback = await CopyPairAsync(root.FullName, "rollback", checkpoint, segment);
    var migrated = await CopyPairAsync(root.FullName, "migrated", checkpoint, segment);
    var paged = await MigrateAsync(migrated);

    // 3. The released package refuses the paged checkpoint as an error and neither downgrades nor rewrites it.
    const string refusal = "rejected=System.IO.InvalidDataException:Incomplete or corrupt ReactiveDB checkpoint or journal segment.";
    await ExpectAsync(released, migrated, refusal, "released package refuses the RDBPAGE1 checkpoint");
    await RequireMigratedAsync(migrated, paged);

    // 4. The current library reopens the paged checkpoint without converting it back to the legacy format.
    await using (var reopened = await DatabaseFile.OpenAsync(migrated, new(), CancellationToken.None))
    {
        Require(await DescribeAsync(reopened.Current) == Expected, "Current library lost state after reopening the paged checkpoint.");
    }

    await RequireMigratedAsync(migrated, paged);

    // 5. The preserved original pair still opens in the released package with the exact pre-migration state.
    await ExpectAsync(released, rollback, Expected, "released package reopens the preserved rollback copy");
    await RequireUnchangedAsync(rollback, checkpoint, segment);
    await Console.Out.WriteLineAsync($"PASS: ReactiveDB {ReleasedVersion} on {framework}: paged migration is one-way; the preserved original pair is the rollback route.");
    return 0;
}
finally
{
    root.Delete(recursive: true);
}

// Reads a fixture and requires its pinned SHA-256.
static async Task<byte[]> PinnedAsync(string path, string sha256)
{
    var bytes = await File.ReadAllBytesAsync(path);
    Require(Convert.ToHexString(SHA256.HashData(bytes)) == sha256, $"{Path.GetFileName(path)} does not match its pinned SHA-256.");
    return bytes;
}

// Restores the exact released package from nuget.org into an isolated cache and publishes a Native AOT reader.
static async Task<string> PublishReleasedAsync(string root, string framework)
{
    var consumer = Directory.CreateDirectory(Path.Combine(root, "consumer")).FullName;
    var cache = Path.Combine(root, "packages");
    var output = Path.Combine(root, "native");
    var project = Path.Combine(consumer, "ReleasedReader.csproj");
    var config = Path.Combine(consumer, "NuGet.Config");
    await WriteConsumerAsync(consumer, project, config, framework);
    const string host = "dotnet";
    const string runtime = "--use-current-runtime";
    _ = await RunAsync(host, "restore", project, "--configfile", config, "--packages", cache, runtime);
    var installed = await File.ReadAllBytesAsync(Path.Combine(cache, "reactivedb", ReleasedVersion, $"reactivedb.{ReleasedVersion}.nupkg"));
    Require(Convert.ToHexString(SHA256.HashData(installed)) == PackageSha256, $"Restored ReactiveDB {ReleasedVersion} does not match its pinned SHA-256.");
    _ = await RunAsync(host, "publish", project, "--disable-build-servers", "--no-restore", "-c", "Release", runtime, "-o", output);
    return Path.Combine(output, OperatingSystem.IsWindows() ? "ReleasedReader.exe" : "ReleasedReader");
}

// Writes an isolated consumer that references only the pinned released package from nuget.org.
static async Task WriteConsumerAsync(string consumer, string project, string config, string framework)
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
          </PropertyGroup>
          <ItemGroup>
            <PackageReference Include="ReactiveDB" Version="[{ReleasedVersion}]" />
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
    await File.WriteAllTextAsync(Path.Combine(consumer, "Program.cs"), """
        using ReactiveDB;

        try
        {
            await using var database = await DatabaseFile.OpenAsync(args[0], new DatabaseSchema(), CancellationToken.None);
            var rows = new List<string>();
            await foreach (var row in database.Current.QuerySql("SELECT id, name FROM items ORDER BY id", CancellationToken.None))
            {
                rows.Add($"{row["id"]}:{row["name"]}");
            }

            Console.WriteLine($"version={database.Current.Version};rows={string.Join(',', rows)}");
            return 0;
        }
        catch (InvalidDataException error)
        {
            Console.WriteLine($"rejected={error.GetType().FullName}:{error.Message}");
            return 0;
        }
        """);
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

// Migrates a copy to RDBPAGE1 with the current library and returns the published bytes.
static async Task<byte[]> MigrateAsync(string path)
{
    await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
    {
        Require(await DescribeAsync(database.Current) == Expected, "Current library recovered unexpected released state.");
        await database.CheckpointPagedAsync(CancellationToken.None);
    }

    var paged = await File.ReadAllBytesAsync(path);
    await RequireMigratedAsync(path, paged);
    await Console.Out.WriteLineAsync("PASS: current library migrated a fresh copy to RDBPAGE1 and pruned the covered segment.");
    return paged;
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
static async Task RequireMigratedAsync(string path, byte[] paged)
{
    Require("RDBPAGE1"u8.SequenceEqual(paged.AsSpan(0, "RDBPAGE1"u8.Length)), "Migration did not publish RDBPAGE1.");
    var current = await File.ReadAllBytesAsync(path);
    Require(current.AsSpan().SequenceEqual(paged), $"{path} was rewritten after migration.");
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
