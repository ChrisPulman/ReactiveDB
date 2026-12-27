#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:package System.Security.Cryptography.Pkcs
#:include PortablePdbIdentity.cs
#:include ReleaseProvenance.cs
#:include ReleaseSignatures.cs

#:include DirectoryCleanup.cs

using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using ReactiveDB.Verification;

const string repository = "https://github.com/ChrisPulman/ReactiveDB";

const string packageBase = "https://api.nuget.org/v3-flatcontainer/reactivedb";

const string symbolBase = "https://www.nuget.org/api/v2/symbolpackage/ReactiveDB";

const string host = "dotnet";

const int sha1HexLength = 40;

const int sha256HexLength = 64;

const int downloadTimeoutMinutes = 2;

var versionPattern = new Regex(@"\A[0-9]+\.[0-9]+\.[0-9]+(?:-[a-z0-9]+(?:[.-][a-z0-9]+)*)?\z", RegexOptions.NonBacktracking);

if (args is not [var version, var packageSha, var symbolsSha, var authorPin, var repositoryPin]
    || !versionPattern.IsMatch(version)
    || !IsHex(packageSha, sha256HexLength) || !IsHex(symbolsSha, sha256HexLength)
    || !IsHex(authorPin, sha256HexLength) || !IsHex(repositoryPin, sha256HexLength))
{
    throw new ArgumentException("Specify a version, NuGet package SHA-256, NuGet symbol archive SHA-256, Certum certificate SHA-256 and NuGet.org repository certificate SHA-256.");
}

if (!OperatingSystem.IsWindows())
{
    throw new PlatformNotSupportedException("Use Windows with x64 Windows SDK SignTool and Native AOT prerequisites.");
}

var scripts = GetScriptsDirectory();

var repoRoot = Directory.GetParent(scripts)!.FullName;

var tag = $"refs/tags/v{version}";

var peeledTag = $"{tag}^{{}}";

var references = await ReleaseSignatures.RunAsync("git", repoRoot, "ls-remote", "--exit-code", repository, tag, peeledTag);

var sourceSha = FindReference(references, peeledTag) ?? FindReference(references, tag);

if (sourceSha is null || !IsHex(sourceSha, sha1HexLength))
{
    throw new InvalidDataException($"Could not resolve the public v{version} tag to a commit.");
}

var temp = Directory.CreateTempSubdirectory("reactivedb-published-");

try
{
    var prefix = Path.Combine(temp.FullName, $"ReactiveDB.{version}");
    var package = $"{prefix}.nupkg";
    using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(downloadTimeoutMinutes) };
    await DownloadAsync(http, $"{packageBase}/{version}/reactivedb.{version}.nupkg", package, packageSha);
    await DownloadAsync(http, $"{symbolBase}/{version}", $"{prefix}.snupkg", symbolsSha);
    await ReleaseSignatures.VerifyPackageAsync(package, authorPin, repositoryPin);
    await ReleaseSignatures.VerifyBinariesAndSymbolsAsync(prefix, version, authorPin);

    // Restore the release's project and use its smoke sources without switching the working tree.
    var sourceZip = Path.Combine(temp.FullName, "source.zip");
    var source = Path.Combine(temp.FullName, "source");
    _ = await ReleaseSignatures.RunAsync(
        "git",
        repoRoot,
        "archive",
        "--format=zip",
        $"--output={sourceZip}",
        sourceSha,
        "Directory.Build.props",
        "Directory.Build.targets",
        "Directory.Packages.props",
        "src/ReactiveDB",
        "samples/Smoke");
    await ZipFile.ExtractToDirectoryAsync(sourceZip, source);
    var library = Path.Combine(source, "src", "ReactiveDB");
    await RunDotnetAsync(
        source,
        "restore",
        Path.Combine(library, "ReactiveDB.csproj"),
        "--source",
        ReleaseSignatures.NuGetServiceIndex,
        "--packages",
        Path.Combine(temp.FullName, "restore"),
        "--no-http-cache",
        "-warnaserror");
    await RunDotnetAsync(repoRoot, "run", "--file", Path.Combine(scripts, "VerifyReleaseOutputs.cs"), "--", temp.FullName, version, sourceSha, Path.Combine(library, "obj", "project.assets.json"));
    await Console.Out.WriteLineAsync($"Verified manifests and direct dependency ranges against the restored source at v{version} ({sourceSha}).");

    foreach (var framework in new[] { "net10.0", "net11.0" })
    {
        await RunDotnetAsync(repoRoot, "run", "--file", Path.Combine(scripts, "TestPackageConsumer.cs"), "--", framework, package, version, Path.Combine(source, "samples", "Smoke"));
    }
}
finally
{
    await ReactiveDB.Verification.DirectoryCleanup.DeleteAsync(temp);
}

static string? FindReference(string references, string name)
{
    var suffix = $"\t{name}";
    foreach (var line in references.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
    {
        if (line.EndsWith(suffix, StringComparison.Ordinal))
        {
            return line[..^suffix.Length];
        }
    }

    return null;
}

static bool IsHex(string value, int length)
{
    if (value.Length != length)
    {
        return false;
    }

    foreach (var character in value)
    {
        if (!char.IsAsciiHexDigit(character))
        {
            return false;
        }
    }

    return true;
}

static string GetScriptsDirectory([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;

static async Task RunDotnetAsync(string workingDirectory, params string[] arguments) =>
    await Console.Out.WriteAsync(await ReleaseSignatures.RunAsync(host, workingDirectory, arguments));

static async Task DownloadAsync(HttpClient http, string address, string path, string expected)
{
    var bytes = await http.GetByteArrayAsync(new Uri(address));
    var actual = Convert.ToHexString(SHA256.HashData(bytes));
    if (!actual.Equals(expected, StringComparison.OrdinalIgnoreCase))
    {
        throw new InvalidDataException($"{Path.GetFileName(path)} SHA-256 is {actual}; expected {expected}.");
    }

    await File.WriteAllBytesAsync(path, bytes);
    await Console.Out.WriteLineAsync($"{Path.GetFileName(path)} SHA-256: {actual}.");
}
