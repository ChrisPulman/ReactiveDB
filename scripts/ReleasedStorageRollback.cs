#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:project ../src/ReactiveDB/ReactiveDB.csproj
#:include ReleasedCatalogGate.cs
#:include DirectoryCleanup.cs

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using ReactiveDB;
using ReactiveDB.Verification;
using Release = (string Version, string PackageHash, string Checkpoint, string Segment, string CheckpointHash, string SegmentHash, int Reader);

const int UsageError = 2;

const string CheckpointName = "items.dbrx";

const string SegmentName = "00000000000000000003.wal";

const string Rows = ";rows=1:checkpoint,2:journal";

const string Refusal = "rejected=System.IO.InvalidDataException:Incomplete or corrupt ReactiveDB checkpoint or journal segment.";

Release[] releases =
[
    ("0.0.1-alpha.1", "B80212BEFD46C24C47E4AE732BF8D4A1C384C1F9424445D49FE20460F564E711", "alpha1.dbrx", SegmentName,
        "219B6528DF1832282411D9B7C2B6A0FD890E4CC16D9B8A60AB329B117C2CD7FD", "10C7B55CC9FC4E58FBDAFB2045A676AC4F71671627B070A5BB1ABC9219954188", ReleasedCatalogGate.DigestReader),
    ("0.0.1-alpha.2", "029BBC41148613B716BCF05428BC8119A675719D8C33E7651689764A398FE36C", "alpha2.dbrx", "alpha2.wal",
        "07A27141F8C002533A1C99D407192D267F59699122A6309255FFCC08C049C30F", "AEE04510192631709ABD51F21571E777675C15C3454799DEAAF8CD3019F41322", ReleasedCatalogGate.DigestReader),
    ("0.0.1-alpha.3", "EE896AD2DD6899F56B82FD8410DA4977F5EE4557EA41B0D3D820ED617E5AB114", "alpha3.dbrx", "alpha3.wal",
        "E59C4C9A4ADAA08C22B9659264EFA3046806D6AD5F67E38E067A0B21DDAF3ADB", "33F7881F19FDF4D194EE572B96C9345225ED8E068C82892101E17E2654425DAD", ReleasedCatalogGate.PagedReader),
    ("0.0.1-alpha.4", "E9843455333D7D67C8B6273147076B5416962048908D694EA5E889D655AD941B", "alpha4.dbrx", "alpha4.wal",
        "FA98C4FC712BEB71100A4458E3B58A77270F0A8B1489DBD3EF72424B1B4AB7CE", "2EC441E97F53A8AE3CCE65FE16C80E5426387ECB8D4B5E23D9BE063EF5EAFB72", ReleasedCatalogGate.VersionReader),
    ("0.0.1-alpha.5", "8F870AEB7F707F3C5806756773F89CE710D34AE45221FEF09B8578D6B3948448", "alpha5.dbrx", "alpha5.wal",
        "F9190C2980E9ABE72EAA05716E502C562DD5A530AC18B90216FD02BFA8E33BEF", "4895406B6AB6F170E2E167E51481A1A1DD605D324FF2E9F4F3EA65964B8A23F1", ReleasedCatalogGate.VersionReader),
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
finally
{
    await ReactiveDB.Verification.DirectoryCleanup.DeleteAsync(root);
}

static async Task VerifyAsync(string root, string cache, string framework, string fixtures, Release release)
{
    var checkpoint = await PinnedAsync(Path.Combine(fixtures, release.Checkpoint), release.CheckpointHash);
    var segment = await PinnedAsync(Path.Combine(fixtures, release.Segment), release.SegmentHash);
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
        var refusal = release.Reader switch
        {
            ReleasedCatalogGate.VersionReader => ReleasedCatalogGate.NewerCheckpoint,
            ReleasedCatalogGate.PagedReader when paged => ReleasedCatalogGate.Malformed,
            _ => Refusal,
        };
        await ExpectAsync(released, path, refusal, $"released-package boundary for {layout}");
        await RequireMigratedAsync(path, migrated);
        await using (var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            Require(await DescribeAsync(reopened.Current) == expected, "Current library lost state after reopening the migrated checkpoint.");
        }

        await RequireMigratedAsync(path, migrated);
    }

    var gate = await CopyPairAsync(root, "catalog-gate", checkpoint, segment);
    await ReleasedCatalogGate.VerifyAsync(gate, async target => (await RunAsync(released, target)).Trim(), release.Reader);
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
    var checkpoint = await File.ReadAllBytesAsync(path);
    var segment = await File.ReadAllBytesAsync(Path.Combine($"{path}.wal", SegmentName));
    _ = Directory.CreateDirectory(destination);
    foreach (var (name, bytes) in new[] { (release.Checkpoint, checkpoint), (release.Segment, segment) })
    {
        await using var target = File.Open(Path.Combine(destination, name), FileMode.CreateNew);
        await target.WriteAsync(bytes);
        await Console.Out.WriteLineAsync($"{name} {bytes.Length} {Convert.ToHexString(SHA256.HashData(bytes))}");
    }

    await Console.Out.WriteLineAsync(report);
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
    await WriteConsumerSourceAsync(consumer, release.Reader >= ReleasedCatalogGate.PagedReader);
}

static Task WriteConsumerSourceAsync(string consumer, bool paged)
{
    var checkpointMethod = paged ? "CheckpointPagedAsync" : "CheckpointAsync";
    return File.WriteAllTextAsync(Path.Combine(consumer, "Program.cs"), $$"""
        using ReactiveDB;

        if (args is [var path, "--write"])
        {
            await using var writer = await DatabaseFile.OpenAsync(path, new DatabaseSchema(), CancellationToken.None);
            await writer.ExecuteSqlAsync("CREATE TABLE items (id INTEGER PRIMARY KEY, name TEXT)", CancellationToken.None);
            await writer.ExecuteSqlAsync("INSERT INTO items VALUES (1, 'checkpoint')", CancellationToken.None);
            await writer.{{checkpointMethod}}(CancellationToken.None);
            await writer.ExecuteSqlAsync("INSERT INTO items VALUES (2, 'journal')", CancellationToken.None);
        }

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
