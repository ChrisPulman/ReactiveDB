#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:include ReleasePackages.cs

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ReactiveDB.Verification;

const int ExistingPackageArgumentCount = 3;

const int SelectedSourceArgumentCount = 4;

if (args.Length is not (1 or ExistingPackageArgumentCount or SelectedSourceArgumentCount) || args[0] is not ("net10.0" or "net11.0"))
{
    throw new ArgumentException("Specify net10.0 or net11.0, optionally followed by an existing package path, expected version and smoke source directory.");
}

var framework = args[0];

var repository = GetRepository();

var useExistingPackage = args.Length >= ExistingPackageArgumentCount;

var smokeSource = args.Length == SelectedSourceArgumentCount
    ? Path.GetFullPath(args[3])
    : Path.Combine(repository, "samples", "Smoke");

var root = Directory.CreateTempSubdirectory("reactivedb-consumer-");

if (root.Parent?.FullName != Path.TrimEndingDirectorySeparator(Path.GetTempPath()) || !root.Name.StartsWith("reactivedb-consumer-", StringComparison.Ordinal))
{
    throw new InvalidOperationException("Unexpected temporary directory.");
}

try
{
    var feed = Path.Combine(root.FullName, "feed");
    var cache = Path.Combine(root.FullName, "packages");
    var output = Path.Combine(root.FullName, "native");
    var project = Path.Combine(root.FullName, "Smoke.csproj");
    var config = Path.Combine(root.FullName, "NuGet.Config");
    var library = Path.Combine(repository, "src", "ReactiveDB", "ReactiveDB.csproj");
    const string host = "dotnet";
    const string strict = "-warnaserror";
    const string runtime = "--use-current-runtime";
    const string configuration = "Release";

    var allPackages = useExistingPackage && Directory.Exists(args[1]);
    var packageIds = allPackages ? ReleasePackages.Ids : ["ReactiveDB"];

    if (allPackages)
    {
        ReleasePackages.Validate(Path.GetFullPath(args[1]), args[2]);
        _ = Directory.CreateDirectory(feed);
        foreach (var id in packageIds)
        {
            var name = $"{id}.{args[2]}.nupkg";
            File.Copy(Path.Combine(Path.GetFullPath(args[1]), name), Path.Combine(feed, name));
        }
    }
    else if (useExistingPackage)
    {
        var supplied = Path.GetFullPath(args[1]);
        if (!File.Exists(supplied) || !string.Equals(Path.GetFileName(supplied), $"ReactiveDB.{args[2]}.nupkg", StringComparison.Ordinal))
        {
            throw new InvalidDataException("Expected an existing package matching the supplied version.");
        }

        _ = Directory.CreateDirectory(feed);
        File.Copy(supplied, Path.Combine(feed, Path.GetFileName(supplied)));
    }
    else
    {
        await RunAsync(host, "pack", library, "-c", configuration, "--no-build", strict, "-o", feed);
    }

    string package;
    if (allPackages)
    {
        package = Path.Combine(feed, $"ReactiveDB.{args[2]}.nupkg");
    }
    else if (Directory.GetFiles(feed, "ReactiveDB.*.nupkg") is [var single])
    {
        package = single;
    }
    else
    {
        throw new InvalidDataException("Expected one locally built package.");
    }

    var version = Path.GetFileNameWithoutExtension(package)["ReactiveDB.".Length..];
    var pattern = new Regex(@"\A[0-9]+\.[0-9]+\.[0-9]+(?:-[a-zA-Z0-9.-]+)?\z", RegexOptions.NonBacktracking);
    if (!pattern.IsMatch(version))
    {
        throw new InvalidDataException("Invalid package version.");
    }

    foreach (var file in Directory.EnumerateFiles(smokeSource, "*.cs"))
    {
        File.Copy(file, Path.Combine(root.FullName, Path.GetFileName(file)));
    }

    if (allPackages)
    {
        await File.WriteAllTextAsync(Path.Combine(root.FullName, "ReleasePackageTypes.cs"), """
            internal static class ReleasePackageTypes
            {
                [System.Runtime.CompilerServices.ModuleInitializer]
                internal static void Verify()
                {
                    System.Type[] types =
                    [
                        typeof(ReactiveDB.Database),
                        typeof(ReactiveDB.AvroFile),
                        typeof(ReactiveDB.DeltaLakeSnapshot),
                        typeof(ReactiveDB.ExcelWorkbook),
                        typeof(ReactiveDB.IcebergSnapshot),
                        typeof(ReactiveDB.MySqlLive),
                        typeof(ReactiveDB.OrcFile),
                        typeof(ReactiveDB.HttpObject),
                        typeof(ReactiveDB.PostgreSqlLive),
                        typeof(ReactiveDB.RelationalDatabase),
                        typeof(ReactiveDB.SqliteLive),
                        typeof(ReactiveDB.SqlServerLive),
                    ];
                    foreach (var type in types)
                    {
                        System.Console.WriteLine(type.FullName);
                    }
                }
            }
            """);
    }

    var references = new StringBuilder();
    var mappings = new StringBuilder();
    foreach (var id in packageIds)
    {
        _ = references.AppendLine($"<PackageReference Include=\"{id}\" Version=\"[{version}]\" />");
        _ = mappings.AppendLine($"<package pattern=\"{id}\" />");
    }

    await File.WriteAllTextAsync(project, $"""
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup>
            <TargetFramework>{framework}</TargetFramework>
            <DefineConstants>$(DefineConstants);{(allPackages ? "FULL_RELEASE" : "CORE_ONLY")}</DefineConstants>
            <OutputType>Exe</OutputType>
            <PublishAot>true</PublishAot>
            <ImplicitUsings>enable</ImplicitUsings>
            <Nullable>enable</Nullable>
            <Features Condition="'{framework}' == 'net11.0'">runtime-async=on</Features>
          </PropertyGroup>
          <ItemGroup>
            {references}
          </ItemGroup>
        </Project>
        """);
    await File.WriteAllTextAsync(config, $"""
        <configuration>
          <packageSources>
            <clear />
            <add key="local" value="./feed" />
            <add key="nuget" value="https://api.nuget.org/v3/index.json" />
          </packageSources>
          <packageSourceMapping>
            <packageSource key="local">{mappings}</packageSource>
            <packageSource key="nuget"><package pattern="*" /></packageSource>
          </packageSourceMapping>
        </configuration>
        """);

    var restoreArguments = new List<string> { "restore", project, "--configfile", config, "--packages", cache, runtime, strict };
    if (useExistingPackage)
    {
        restoreArguments.Add("--no-http-cache");
    }

    await RunAsync(host, [.. restoreArguments]);
    var localHash = await HashAsync(package);
    foreach (var id in packageIds)
    {
        var name = $"{id}.{version}.nupkg";
        var installed = Path.Combine(cache, id.ToLowerInvariant(), version.ToLowerInvariant(), name.ToLowerInvariant());
        var expectedHash = await HashAsync(Path.Combine(feed, name));
        var installedHash = await HashAsync(installed);
        if (!CryptographicOperations.FixedTimeEquals(expectedHash, installedHash))
        {
            throw new InvalidDataException($"{id} restored SHA256 {Convert.ToHexString(installedHash)} differs from local SHA256 {Convert.ToHexString(expectedHash)}.");
        }
    }

    await RunAsync(host, "publish", project, "--disable-build-servers", "--no-restore", "-c", configuration, runtime, strict, "-o", output);
    await RunAsync(Path.Combine(output, OperatingSystem.IsWindows() ? "Smoke.exe" : "Smoke"));
    await Console.Out.WriteLineAsync($"Verified ReactiveDB {version} on {framework} from the local package.");
    var summaryPath = Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY");
    if (useExistingPackage || summaryPath is { Length: > 0 })
    {
        await RecordDependenciesAsync(Path.Combine(root.FullName, "obj", "project.assets.json"), framework, localHash, summaryPath);
    }
}
finally
{
    root.Delete(recursive: true);
}

static string GetRepository([CallerFilePath] string path = "") =>
    Directory.GetParent(path)!.Parent!.FullName;

static async Task<byte[]> HashAsync(string path)
{
    await using var stream = File.OpenRead(path);
    return await SHA256.HashDataAsync(stream);
}

static async Task RecordDependenciesAsync(string assetsPath, string framework, byte[] packageHash, string? summaryPath)
{
    await using var stream = File.OpenRead(assetsPath);
    using var assets = await JsonDocument.ParseAsync(stream);
    var rid = System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier;
    var nativeRuntimePack = $"Microsoft.NETCore.App.Runtime.NativeAOT.{rid}";
    string? nativeRuntimeVersion = null;
    foreach (var dependency in assets.RootElement.GetProperty("project").GetProperty("frameworks").GetProperty(framework).GetProperty("downloadDependencies").EnumerateArray())
    {
        if (!dependency.GetProperty("name").ValueEquals(nativeRuntimePack))
        {
            continue;
        }

        nativeRuntimeVersion = dependency.GetProperty("version").GetString();
        break;
    }

    if (string.IsNullOrEmpty(nativeRuntimeVersion))
    {
        throw new InvalidDataException($"Missing Native AOT runtime pack {nativeRuntimePack} for {framework}.");
    }

    var report = new StringBuilder();
    _ = report.AppendLine()
        .AppendLine($"### Restored package inventory ({framework})")
        .AppendLine()
        .AppendLine($"ReactiveDB artifact SHA-256: `{Convert.ToHexString(packageHash)}`")
        .AppendLine()
        .AppendLine($"Native AOT runtime pack: `{nativeRuntimePack}` `{nativeRuntimeVersion}`")
        .AppendLine()
        .AppendLine("| Package/version | NuGet SHA-512 |")
        .AppendLine("| --- | --- |");
    foreach (var library in assets.RootElement.GetProperty("libraries").EnumerateObject())
    {
        if (!library.Value.GetProperty("type").ValueEquals("package"))
        {
            continue;
        }

        var hash = library.Value.GetProperty("sha512").GetString();
        if (string.IsNullOrEmpty(hash))
        {
            throw new InvalidDataException($"Missing restored package hash for {library.Name}.");
        }

        _ = report.AppendLine($"| `{library.Name}` | `{hash}` |");
    }

    var inventory = report.AppendLine().ToString();
    await Console.Out.WriteAsync(inventory);
    if (summaryPath is { Length: > 0 })
    {
        await File.AppendAllTextAsync(summaryPath, inventory);
    }
}

static async Task RunAsync(string executable, params string[] arguments)
{
    var start = new ProcessStartInfo(executable) { UseShellExecute = false };
    start.Environment["MSBUILDDISABLENODEREUSE"] = "1";
    foreach (var argument in arguments)
    {
        start.ArgumentList.Add(argument);
    }

    using var process = Process.Start(start) ?? throw new InvalidOperationException($"Unable to start {executable}.");
#if NET11_0_OR_GREATER
    var status = await process.WaitForExitStatusAsync();
    var succeeded = status is { ExitCode: 0, Signal: null, Canceled: false };
#else
    await process.WaitForExitAsync();
    var status = process.ExitCode;
    var succeeded = status == 0;
#endif
    if (!succeeded)
    {
        throw new InvalidOperationException($"{executable} failed with status {status}.");
    }
}
