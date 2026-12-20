#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Text.Json;

// MSBuild evaluation includes imported metadata and conditions without restoring or building.
var root = Path.GetFullPath(args.Length == 0 ? Directory.GetCurrentDirectory() : args[0]);
while (!File.Exists(Path.Combine(root, "Directory.Build.props")))
{
    root = Directory.GetParent(root)?.FullName ?? throw new InvalidOperationException("Repository root not found.");
}

var permitted = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
{
    ["ReactiveDB"] = [],
    ["ReactiveDB.Relational"] = [],
    ["ReactiveDB.Sqlite"] = ["ReactiveDB", "ReactiveDB.Relational"],
    ["ReactiveDB.PostgreSql"] = ["ReactiveDB.Relational"],
    ["ReactiveDB.MySql"] = ["ReactiveDB.Relational"],
    ["ReactiveDB.SqlServer"] = ["ReactiveDB.Relational"],
};
var failures = new List<string>();
var projects = Directory.GetFiles(Path.Combine(root, "src"), "*.csproj", SearchOption.AllDirectories);
var core = projects.Single(path => Path.GetFileNameWithoutExtension(path) == "ReactiveDB");
using var baseline = await Evaluate(core, null);
var targets = Property(baseline, "TargetFrameworks").Split(';', StringSplitOptions.RemoveEmptyEntries).Order().ToArray();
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
    var actualTargets = Property(outer, "TargetFrameworks").Split(';', StringSplitOptions.RemoveEmptyEntries).Order().ToArray();
    Check(actualTargets.SequenceEqual(targets), "target frameworks must match core");
    foreach (var target in targets)
    {
        using var evaluation = await Evaluate(path, target);
        foreach (var flag in new[] { "IsAotCompatible", "IsTrimmable" })
        {
            Check(Property(evaluation, flag).Equals("true", StringComparison.OrdinalIgnoreCase), $"{target}: {flag} must be true");
        }

        Check(!Property(evaluation, "IsPackable").Equals("false", StringComparison.OrdinalIgnoreCase), $"{target}: package must be packable");
        foreach (var field in new[] { "PackageId", "Authors", "PackageLicenseExpression", "Description", "PackageProjectUrl", "RepositoryUrl", "RepositoryType", "PackageReadmeFile", "PackageIcon" })
        {
            Check(!string.IsNullOrWhiteSpace(Property(evaluation, field)), $"{target}: missing {field}");
        }

        Check(Property(evaluation, "PackageId").Equals(name, StringComparison.Ordinal), $"{target}: PackageId must match project name");
        foreach (var reference in Items(evaluation, "ProjectReference"))
        {
            var identity = reference.GetProperty("Identity").GetString()!;
            var destination = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, identity));
            Check(projects.Contains(destination, StringComparer.OrdinalIgnoreCase)
                && allowed.Contains(Path.GetFileNameWithoutExtension(destination), StringComparer.OrdinalIgnoreCase),
                $"{target}: forbidden project reference {identity}");
        }

        foreach (var reference in Items(evaluation, "PackageReference"))
        {
            var identity = reference.GetProperty("Identity").GetString()!;
            var developmentOnly = reference.TryGetProperty("PrivateAssets", out var assets)
                && assets.GetString()!.Equals("all", StringComparison.OrdinalIgnoreCase)
                && identity is "MinVer" or "StyleSharp.Analyzers" or "PerformanceSharp.Analyzers" or "SecuritySharp.Analyzers" or "Roslynator.Analyzers";
            var existingCore = name == "ReactiveDB" && identity is "ZstdSharp.Port" or "ReactiveUI.Primitives" or "ReactiveUI.Primitives.Async";
            Check(developmentOnly || existingCore, $"{target}: new runtime package dependency {identity}");
        }
    }

    Check(packageIds.Add(Property(outer, "PackageId")), "duplicate PackageId");
    Console.WriteLine($"Audited {name}");

    void Check(bool valid, string message)
    {
        if (!valid)
        {
            failures.Add($"{name}: {message}");
        }
    }
}

foreach (var absent in permitted.Keys.Where(name => !projects.Any(path => Path.GetFileNameWithoutExtension(path).Equals(name, StringComparison.OrdinalIgnoreCase))))
{
    Console.WriteLine($"Optional project not present: {absent}");
}

foreach (var failure in failures.Distinct())
{
    Console.Error.WriteLine(failure);
}

return failures.Count == 0 ? 0 : 1;

static string Property(JsonDocument document, string name) => document.RootElement.GetProperty("Properties").GetProperty(name).GetString() ?? string.Empty;

static IEnumerable<JsonElement> Items(JsonDocument document, string name) => document.RootElement.GetProperty("Items").GetProperty(name).EnumerateArray();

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
    await process.WaitForExitAsync();
    if (process.ExitCode != 0)
    {
        throw new InvalidOperationException($"MSBuild evaluation failed for {path}: {await error}\n{await output}");
    }

    return JsonDocument.Parse(await output);
}
