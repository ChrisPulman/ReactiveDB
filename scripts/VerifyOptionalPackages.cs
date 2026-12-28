#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:include ReleasePackages.cs

using System.Diagnostics;
using System.Text.Json;
using ReactiveDB.Verification;

const string CoreName = "ReactiveDB";

const string PackageIdName = "PackageId";

// MSBuild evaluation includes imported metadata and conditions without restoring or building.
var root = Path.GetFullPath(args.Length == 0 ? Directory.GetCurrentDirectory() : args[0]);

while (!File.Exists(Path.Combine(root, "Directory.Build.props")))
{
    root = Directory.GetParent(root)?.FullName ?? throw new InvalidOperationException("Repository root not found.");
}

var permitted = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);

foreach (var id in ReleasePackages.Ids)
{
    permitted.Add(id, ReleasePackages.Dependencies(id));
}

var failures = new List<string>();

var projects = Directory.GetFiles(Path.Combine(root, "src"), "*.csproj", SearchOption.AllDirectories);

var core = Array.Find(projects, static path => Path.GetFileNameWithoutExtension(path) == CoreName)
    ?? throw new InvalidOperationException("Core project not found.");

using var baseline = await Evaluate(core, null);

var targets = Property(baseline, "TargetFrameworks").Split(';', StringSplitOptions.RemoveEmptyEntries);

Array.Sort(targets, StringComparer.Ordinal);

if (targets.Length == 0)
{
    failures.Add("Core must declare TargetFrameworks.");
}

var packageIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

foreach (var path in projects)
{
    var name = Path.GetFileNameWithoutExtension(path);
    if (!permitted.TryGetValue(name, out var allowed))
    {
        failures.Add($"{name}: unclassified source project; declare its dependency direction before shipping.");
        continue;
    }

    using var outer = await Evaluate(path, null);
    var actualTargets = Property(outer, "TargetFrameworks").Split(';', StringSplitOptions.RemoveEmptyEntries);
    Array.Sort(actualTargets, StringComparer.Ordinal);
    Check(actualTargets.AsSpan().SequenceEqual(targets), "target frameworks must match core");
    foreach (var target in targets)
    {
        using var evaluation = await Evaluate(path, target);
        foreach (var flag in new[] { "IsAotCompatible", "IsTrimmable" })
        {
            Check(Property(evaluation, flag).Equals("true", StringComparison.OrdinalIgnoreCase), $"{target}: {flag} must be true");
        }

        Check(Property(evaluation, PackageIdName).Equals(name, StringComparison.Ordinal), $"{target}: package ID must match its release project");
        Check(!Property(evaluation, "IsPackable").Equals("false", StringComparison.OrdinalIgnoreCase), $"{target}: package must be packable");
        foreach (var field in new[] { PackageIdName, "Authors", "PackageLicenseExpression", "Description", "PackageProjectUrl", "RepositoryUrl", "RepositoryType", "PackageReadmeFile", "PackageIcon" })
        {
            Check(!string.IsNullOrWhiteSpace(Property(evaluation, field)), $"{target}: missing {field}");
        }

        Check(Property(evaluation, PackageIdName).Equals(name, StringComparison.Ordinal), $"{target}: PackageId must match project name");
        foreach (var reference in Items(evaluation, "ProjectReference"))
        {
            var identity = reference.GetProperty("Identity").GetString()!;
            var destination = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, identity));
            Check(
                Array.Exists(projects, candidate => candidate.Equals(destination, StringComparison.OrdinalIgnoreCase))
                && Array.Exists(allowed, candidate => candidate.Equals(Path.GetFileNameWithoutExtension(destination), StringComparison.OrdinalIgnoreCase)),
                $"{target}: forbidden project reference {identity}");
        }

        foreach (var reference in Items(evaluation, "PackageReference"))
        {
            var identity = reference.GetProperty("Identity").GetString()!;
            var developmentOnly = reference.TryGetProperty("PrivateAssets", out var assets)
                && assets.GetString()!.Equals("all", StringComparison.OrdinalIgnoreCase)
                && identity is "MinVer" or "StyleSharp.Analyzers" or "PerformanceSharp.Analyzers" or "SecuritySharp.Analyzers" or "Roslynator.Analyzers";
            var existingCore = name == CoreName && identity is "K4os.Compression.LZ4" or "System.IO.Hashing" or "ZstdSharp.Port" or "ReactiveUI.Primitives" or "ReactiveUI.Primitives.Async";
            var formatCompression = name is "ReactiveDB.Orc" or "ReactiveDB.Avro" && identity == "ZstdSharp.Port";
            Check(developmentOnly || existingCore || formatCompression, $"{target}: new runtime package dependency {identity}");
        }
    }

    Check(packageIds.Add(Property(outer, PackageIdName)), "duplicate PackageId");
    await Console.Out.WriteLineAsync($"Audited {name}");

    void Check(bool valid, string message)
    {
        if (!valid)
        {
            failures.Add($"{name}: {message}");
        }
    }
}

foreach (var absent in permitted.Keys)
{
    if (!Array.Exists(projects, path => Path.GetFileNameWithoutExtension(path).Equals(absent, StringComparison.OrdinalIgnoreCase)))
    {
        failures.Add($"Missing release project {absent}.");
    }
}

foreach (var failure in new HashSet<string>(failures, StringComparer.Ordinal))
{
    await Console.Error.WriteLineAsync(failure);
}

return failures.Count == 0 ? 0 : 1;

static string Property(JsonDocument document, string name) => document.RootElement.GetProperty("Properties").GetProperty(name).GetString() ?? string.Empty;

static IEnumerable<JsonElement> Items(JsonDocument document, string name) => document.RootElement.GetProperty(nameof(Items)).GetProperty(name).EnumerateArray();

static async Task<JsonDocument> Evaluate(string path, string? target)
{
    var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
    foreach (var argument in new[]
    {
        "msbuild", path, "-nologo",
        "-getProperty:TargetFrameworks,PackageId,Authors,PackageLicenseExpression,Description,PackageProjectUrl,RepositoryUrl,RepositoryType,PackageReadmeFile,PackageIcon,IsAotCompatible,IsTrimmable,IsPackable",
        "-getItem:ProjectReference,PackageReference",
    })
    {
        start.ArgumentList.Add(argument);
    }

    if (target is not null)
    {
        start.ArgumentList.Add($"-property:TargetFramework={target}");
    }

    using var process = Process.Start(start) ?? throw new InvalidOperationException("Cannot start MSBuild.");
    var output = process.StandardOutput.ReadToEndAsync();
    var error = process.StandardError.ReadToEndAsync();
#if NET11_0_OR_GREATER
    var status = await process.WaitForExitStatusAsync();
    var failed = status.Signal is not null || status.Canceled || status.ExitCode != 0;
#else
    // With no cancellation token, a nonzero exit code also covers a process terminated by a signal.
    await process.WaitForExitAsync();
    var failed = process.ExitCode != 0;
#endif
    if (failed)
    {
        throw new InvalidOperationException($"MSBuild evaluation failed for {path}: {await error}\n{await output}");
    }

    return JsonDocument.Parse(await output);
}
