#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:project ../src/ReactiveDB/ReactiveDB.csproj
#:include ReleasedCatalogGate.cs
#:include ReleasedConsumer.cs
#:include DirectoryCleanup.cs
#:include ReleasedPackage.cs
#:include DownloadRetryHandler.cs

using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using ReactiveDB;
using ReactiveDB.Verification;
using Release = (string Version, string PackageHash);

const int UsageError = 2;

const string CheckpointName = "items.dbrx";

const string SegmentName = "00000000000000000003.wal";

const string Rows = ";rows=1:checkpoint,2:journal";

Release[] releases =
[
    (ReleasedPackage.Version, ReleasedPackage.Digest),
];

var selected = args is ["--capture", var version, _] ? FindRelease(releases, version) : null;

if (args.Length != 0 && selected is null)
{
    await Console.Error.WriteLineAsync("Usage: dotnet run --file scripts/ReleasedStorageRollback.cs -p:TargetFramework=<net10.0|net11.0> -- [--capture <released-version> <new-directory>]");
    return UsageError;
}

foreach (var release in releases)
{
    if (release.PackageHash.Length != 0 || (selected.HasValue && selected.Value != release))
    {
        continue;
    }

    await Console.Error.WriteLineAsync($"ReactiveDB {release.Version} has no pinned GitHub SHA-256. Capture and rollback require the published package.");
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

static Release? FindRelease(Release[] releases, string version)
{
    foreach (var release in releases)
    {
        if (release.Version == version)
        {
            return release;
        }
    }

    return null;
}

static async Task VerifyAsync(string root, string cache, string framework, string fixtures, Release release)
{
    var hashes = await File.ReadAllLinesAsync(Path.Combine(fixtures, $"{release.Version}.sha256"));
    var checkpoint = await PinnedAsync(Path.Combine(fixtures, $"{release.Version}.dbrx"), hashes);
    var segment = await PinnedAsync(Path.Combine(fixtures, $"{release.Version}.wal"), hashes);
    _ = await PinnedAsync(Path.Combine(fixtures, $"{release.Version}-catalog.dbrx"), hashes);
    _ = await PinnedAsync(Path.Combine(fixtures, $"{release.Version}-catalog.wal"), hashes);
    var released = await ReleasedConsumer.PublishAsync(root, cache, framework, release);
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
        await ExpectAsync(released, path, expected, $"released package reopens {layout}");
        await RequireMigratedAsync(path, migrated);
        await using (var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            Require(await DescribeAsync(reopened.Current) == expected, "Current library lost state after reopening the migrated checkpoint.");
        }

        await RequireMigratedAsync(path, migrated);
    }

    var gate = await CopyPairAsync(root, "catalog-gate", checkpoint, segment);
    await ReleasedCatalogGate.VerifyAsync(gate, async target => (await ReleasedConsumer.RunAsync(released, target)).Trim());
    await ExpectAsync(released, rollback, expected, "released package reopens the preserved rollback copy");
    await RequireUnchangedAsync(rollback, checkpoint, segment);
    await Console.Out.WriteLineAsync($"PASS: ReactiveDB {release.Version} on {framework} recovered the released rows and version and enforced the migration and catalog compatibility boundaries.");
}

static async Task CaptureAsync(string root, string cache, string framework, Release release, string destination)
{
    Require(!Directory.Exists(destination), $"Capture directory already exists: {destination}.");
    var reader = await ReleasedConsumer.PublishAsync(root, cache, framework, release);
    var hashes = new List<string>();
    foreach (var catalog in new[] { false, true })
    {
        var prefix = catalog ? $"{release.Version}-catalog" : release.Version;
        var path = Path.Combine(root, $"{prefix}.dbrx");
        var report = (await ReleasedConsumer.RunAsync(reader, path, catalog ? "--write-catalog" : "--write")).Trim();
        var expected = catalog ? "version=12;rows=1:checkpoint,10:journal" : $"version=3{Rows}";
        Require(report == expected, $"Unexpected capture report: {report}");
        var segment = Path.Combine($"{path}.wal", catalog ? "00000000000000000012.wal" : SegmentName);
        _ = Directory.CreateDirectory(destination);
        foreach (var (name, source) in new[] { ($"{prefix}.dbrx", path), ($"{prefix}.wal", segment) })
        {
            var bytes = await File.ReadAllBytesAsync(source);
            await using var target = File.Open(Path.Combine(destination, name), FileMode.CreateNew);
            await target.WriteAsync(bytes);
            var hash = Convert.ToHexString(SHA256.HashData(bytes));
            hashes.Add($"{hash}  {name}");
            await Console.Out.WriteLineAsync($"{name} {bytes.Length} {hash}");
        }

        await Console.Out.WriteLineAsync(report);
    }

    await File.WriteAllLinesAsync(Path.Combine(destination, $"{release.Version}.sha256"), hashes);
}

// Reads a fixture and requires its pinned SHA-256.
static async Task<byte[]> PinnedAsync(string path, string[] hashes)
{
    var bytes = await File.ReadAllBytesAsync(path);
    var entry = $"{Convert.ToHexString(SHA256.HashData(bytes))}  {Path.GetFileName(path)}";
    Require(Array.IndexOf(hashes, entry) >= 0, $"{Path.GetFileName(path)} does not match its pinned SHA-256.");
    return bytes;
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
    var report = (await ReleasedConsumer.RunAsync(reader, path)).Trim();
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
