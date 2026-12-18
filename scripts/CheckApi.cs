#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Xml.Linq;

const int ArgumentCount = 2;

const int InvalidInputExitCode = 2;

if (args.Length != ArgumentCount || string.IsNullOrWhiteSpace(args[0]) || string.IsNullOrWhiteSpace(args[1]))
{
    await Console.Error.WriteLineAsync("Usage: dotnet run --file scripts/CheckApi.cs -- <baseline.nupkg> <candidate.nupkg>");
    return InvalidInputExitCode;
}

try
{
    var baseline = Path.GetFullPath(args[0]);
    var candidate = Path.GetFullPath(args[1]);
    var baselineId = ValidatePackage(baseline);
    var candidateId = ValidatePackage(candidate);
    if (!string.Equals(baselineId, candidateId, StringComparison.OrdinalIgnoreCase))
    {
        throw new InvalidDataException("Package IDs must match.");
    }

    var repository = GetRepository();
    var manifest = Path.Combine(repository, ".config", "dotnet-tools.json");
    var restored = await RunAsync(repository, "tool", "restore", "--tool-manifest", manifest);
    return restored != 0 ? restored : await RunAsync(repository, "tool", "run", "apicompat", "--", "package", candidate, "--baseline-package", baseline);
}
catch (Exception exception) when (exception is IOException or InvalidDataException or ArgumentException or InvalidOperationException or System.Xml.XmlException or System.ComponentModel.Win32Exception)
{
    await Console.Error.WriteLineAsync(exception.Message);
    return InvalidInputExitCode;
}

// Validate local inputs and require both supported framework contracts.
static string ValidatePackage(string path)
{
    if (!File.Exists(path) || !string.Equals(Path.GetExtension(path), ".nupkg", StringComparison.OrdinalIgnoreCase))
    {
        throw new ArgumentException("Supply an existing local .nupkg file.");
    }

    using var package = ZipFile.OpenRead(path);
    foreach (var framework in new[] { "net10.0", "net11.0" })
    {
        if (!HasAssembly(package, framework))
        {
            throw new InvalidDataException($"Package {path} must contain an assembly for {framework}.");
        }
    }

    return ReadIdentity(package);
}

// Read the NuGet package identity without loading assemblies.
static string ReadIdentity(ZipArchive package)
{
    using var specificationStream = GetSpecification(package).Open();
    var document = XDocument.Load(specificationStream);
    var xmlNamespace = document.Root?.Name.Namespace ?? XNamespace.None;
    var id = document.Root?.Element(xmlNamespace + "metadata")?.Element(xmlNamespace + "id")?.Value;
    if (string.IsNullOrWhiteSpace(id))
    {
        throw new InvalidDataException("Package ID is missing.");
    }

    return id;
}

// Require a single root package specification.
static ZipArchiveEntry GetSpecification(ZipArchive package)
{
    ZipArchiveEntry? specification = null;
    foreach (var entry in package.Entries)
    {
        if (entry.FullName.Contains('/') || !entry.FullName.EndsWith(".nuspec", StringComparison.OrdinalIgnoreCase))
        {
            continue;
        }

        if (specification is not null)
        {
            throw new InvalidDataException("Expected one root package specification.");
        }

        specification = entry;
    }

    return specification ?? throw new InvalidDataException("Package specification is missing.");
}

// Avoid treating nested or unrelated framework assets as a contract.
static bool HasAssembly(ZipArchive package, string framework)
{
    foreach (var entry in package.Entries)
    {
        if (entry.FullName.Split('/') is not ["lib" or "ref", var target, var assembly])
        {
            continue;
        }

        if (!string.Equals(target, framework, StringComparison.Ordinal) || !assembly.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
        {
            continue;
        }

        return true;
    }

    return false;
}

// Locate the repository independently of the invocation directory.
[MethodImpl(MethodImplOptions.AggressiveInlining)]
static string GetRepository([CallerFilePath] string source = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(source)!, ".."));

// Run the local tool without shell interpretation and preserve diagnostics.
static async Task<int> RunAsync(string directory, params string[] arguments)
{
    var start = new ProcessStartInfo("dotnet") { WorkingDirectory = directory, UseShellExecute = false };
    foreach (var argument in arguments)
    {
        start.ArgumentList.Add(argument);
    }

    using var process = Process.Start(start) ?? throw new InvalidOperationException("Unable to start dotnet.");
    var status = await process.WaitForExitStatusAsync();
    return status.Signal is not null || status.Canceled ? 1 : status.ExitCode;
}
