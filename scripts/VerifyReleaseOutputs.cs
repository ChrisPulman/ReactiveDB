#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:include ReleasePackages.cs

using System.IO.Compression;
using System.Text.Json;
using System.Xml.Linq;
using ReactiveDB.Verification;

const string packageExtension = "nupkg";

const string net10 = "net10.0";

const string net11 = "net11.0";

const string versionField = "version";

const int fullSet = 3;

const int coreOnly = 4;

if (args.Length is not (fullSet or coreOnly) || !IsCommitSha(args[2]))
{
    throw new ArgumentException("Specify the package directory, release version, full source commit SHA and optionally core library restore assets.");
}

var directory = args[0];

var releaseVersion = args[1];

var sourceSha = args[2];

var packageIds = args.Length == fullSet ? ReleasePackages.Ids : new[] { "ReactiveDB" };

if (args.Length == fullSet)
{
    ReleasePackages.Validate(directory, releaseVersion);
}

foreach (var packageId in packageIds)
{
    var assetsPath = args.Length == coreOnly ? args[3] : Path.Combine("src", packageId, "obj", "project.assets.json");
    using var assetsStream = File.OpenRead(assetsPath);
    using var assets = JsonDocument.Parse(assetsStream);
    var frameworks = assets.RootElement.GetProperty("project").GetProperty("frameworks");
    foreach (var extension in new[] { packageExtension, "snupkg" })
    {
        var name = $"{packageId}.{releaseVersion}.{extension}";
        if (Path.GetFileName(name) != name)
        {
            throw new ArgumentException("Invalid release version.");
        }

        using var archive = ZipFile.OpenRead(Path.Combine(directory, name));
        using var manifest = archive.GetEntry($"{packageId}.nuspec")?.Open()
            ?? throw new InvalidDataException($"Missing package metadata in {name}.");
        var package = XElement.Load(manifest);
        var ns = package.Name.Namespace;
        var metadata = package.Element(ns + "metadata");
        if (package.Name.LocalName != "package"
            || (string?)metadata?.Element(ns + "id") != packageId
            || (string?)metadata.Element(ns + versionField) != releaseVersion
            || !string.Equals((string?)metadata.Element(ns + "repository")?.Attribute("commit"), sourceSha, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"The package identity, version or source commit in {name} does not match the release candidate.");
        }

        if (extension == packageExtension)
        {
            VerifyDependencies(metadata, frameworks, packageId, releaseVersion);
        }

        VerifyAssets(archive, name, $"{packageId}.{(extension == packageExtension ? "dll" : "pdb")}");
    }
}

static void VerifyAssets(ZipArchive archive, string packageName, string fileName)
{
    var pending = new HashSet<string>(StringComparer.Ordinal) { $"lib/{net10}/{fileName}", $"lib/{net11}/{fileName}" };
    foreach (var entry in archive.Entries)
    {
        var extension = Path.GetExtension(entry.Name);
        if (!extension.Equals(".dll", StringComparison.OrdinalIgnoreCase)
            && !extension.Equals(".exe", StringComparison.OrdinalIgnoreCase)
            && !extension.Equals(".pdb", StringComparison.OrdinalIgnoreCase))
        {
            continue;
        }

        if (entry.Length == 0 || !pending.Remove(entry.FullName))
        {
            throw new InvalidDataException($"Empty, duplicate or unexpected binary asset '{entry.FullName}' in {packageName}.");
        }
    }

    if (pending.Count != 0)
    {
        throw new InvalidDataException($"Missing assets in {packageName}: {string.Join(", ", pending)}.");
    }
}

static void VerifyDependencies(XElement metadata, JsonElement frameworks, string packageId, string releaseVersion)
{
    var ns = metadata.Name.Namespace;
    var dependencyGroups = metadata.Element(ns + "dependencies")
        ?? throw new InvalidDataException("Missing package dependencies.");
    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    foreach (var group in dependencyGroups.Elements())
    {
        var target = (string?)group.Attribute("targetFramework");
        if (group.Name != ns + "group" || target is not (net10 or net11) || !seen.Add(target))
        {
            throw new InvalidDataException($"Unexpected or duplicate dependency group '{target}'.");
        }

        var expected = ReadExpectedDependencies(frameworks.GetProperty(target));
        foreach (var projectReference in ReleasePackages.Dependencies(packageId))
        {
            expected.Add(projectReference, NormalizeRange(releaseVersion));
        }

        VerifyDependencyGroup(group, target, expected);
    }

    if (!seen.Contains(net10) || !seen.Contains(net11))
    {
        throw new InvalidDataException($"Expected dependency groups for {net10} and {net11}.");
    }
}

static Dictionary<string, string> ReadExpectedDependencies(JsonElement framework)
{
    var expected = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    if (!framework.TryGetProperty("dependencies", out var dependencies))
    {
        return expected;
    }

    foreach (var reference in dependencies.EnumerateObject())
    {
        if (reference.Value.TryGetProperty("suppressParent", out var suppressed) && suppressed.ValueEquals("All"))
        {
            continue;
        }

        var range = reference.Value.GetProperty(versionField).GetString()
            ?? throw new InvalidDataException($"Missing restored dependency version for '{reference.Name}'.");
        expected.Add(reference.Name, NormalizeRange(range));
    }

    return expected;
}

static void VerifyDependencyGroup(XElement group, string target, Dictionary<string, string> expected)
{
    foreach (var dependency in group.Elements())
    {
        var id = (string?)dependency.Attribute("id");
        var range = (string?)dependency.Attribute(versionField);
        if (dependency.Name != group.Name.Namespace + "dependency" || id is null || range is null
            || !expected.Remove(id, out var expectedRange)
            || !string.Equals(NormalizeRange(range), expectedRange, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"Unexpected dependency '{id}' version '{range}' for {target}.");
        }
    }

    if (expected.Count != 0)
    {
        throw new InvalidDataException($"Missing package dependencies for {target}: {string.Join(", ", expected.Keys)}.");
    }
}

static string NormalizeRange(string range)
{
    // NuGet assets express an inclusive minimum as "[version, )"; pack emits just "version".
    const int minimumRangeSuffixLength = 2;
    var compact = range.Replace(" ", string.Empty, StringComparison.Ordinal);
    return compact.StartsWith('[') && compact.EndsWith(",)", StringComparison.Ordinal)
        ? compact[1..^minimumRangeSuffixLength]
        : compact;
}

static bool IsCommitSha(string value)
{
    const int sha1HexLength = 40;
    const int sha256HexLength = 64;
    if (value.Length is not (sha1HexLength or sha256HexLength))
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
