#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml.Linq;

const int ExpectedCount = 17;

const int MaximumArguments = 2;

const int InventoryEnd = 4;

const int SalesStart = 5;

const int SalesEnd = 12;

const int FileSample = 13;

const int CsvSample = 14;

const int UnnestSample = 15;

const int UnpivotSample = 16;

if (args.Length is < 1 or > MaximumArguments)
{
    throw new ArgumentException("Usage: dotnet run scripts/CheckReadme.cs -- <local.nupkg> [README.md]");
}

var package = Path.GetFullPath(args[0]);

var readme = Path.GetFullPath(args.Length == MaximumArguments ? args[1] : "README.md");

using var archive = await ZipFile.OpenReadAsync(package, CancellationToken.None);

ZipArchiveEntry? spec = null;

foreach (var entry in archive.Entries)
{
    if (!entry.FullName.EndsWith(".nuspec", StringComparison.Ordinal))
    {
        continue;
    }

    if (spec is not null)
    {
        throw new InvalidDataException("Multiple package manifests.");
    }

    spec = entry;
}

ArgumentNullException.ThrowIfNull(spec);

using var stream = await spec.OpenAsync(CancellationToken.None);

var manifest = XDocument.Load(stream);

var ns = manifest.Root!.Name.Namespace;

var metadata = manifest.Root.Element(ns + "metadata") ?? throw new InvalidDataException("Missing metadata.");

var id = metadata.Element(ns + "id")!.Value;

var version = metadata.Element(ns + "version")!.Value;

if (id != "ReactiveDB")
{
    throw new InvalidDataException("Expected a local ReactiveDB package.");
}

var text = (await File.ReadAllTextAsync(readme)).Replace("\r\n", "\n");

var samples = new List<string>();

var matches = ReadmeSmoke.Patterns.Blocks().Matches(text);

for (var index = 0; index < matches.Count; index++)
{
    samples.Add(matches[index].Groups[1].Value);
}

var blocks = samples.ToArray();

if (blocks.Length != ExpectedCount)
{
    throw new InvalidDataException($"Expected {ExpectedCount} C# blocks; found {blocks.Length}. Update the explicit context map when samples change.");
}

// Each range is one independent program; continuation blocks retain their original order.
(int Start, int End, string Imports)[] groups =
    [(0, InventoryEnd, string.Empty), (SalesStart, SalesEnd, string.Empty), (FileSample, FileSample, string.Empty), (CsvSample, CsvSample, string.Empty),
     (UnnestSample, UnnestSample, "using ReactiveDB;\nusing ReactiveUI.Primitives.Async;\n"),
     (UnpivotSample, UnpivotSample, "using ReactiveDB;\nusing ReactiveUI.Primitives;\nusing ReactiveUI.Primitives.Async;\n")];

var root = Directory.CreateTempSubdirectory("reactivedb-readme-");

try
{
    var feed = Directory.CreateDirectory(Path.Combine(root.FullName, "feed"));
    File.Copy(package, Path.Combine(feed.FullName, Path.GetFileName(package)));
    var config = new XElement(
        "configuration",
        new XElement(
            "packageSources",
            new XElement("clear"),
            new XElement("add", new XAttribute("key", "local"), new XAttribute("value", feed.FullName)),
            new XElement("add", new XAttribute("key", "nuget"), new XAttribute("value", "https://api.nuget.org/v3/index.json"))),
        new XElement(
            "packageSourceMapping",
            new XElement("packageSource", new XAttribute("key", "local"), new XElement(nameof(package), new XAttribute("pattern", "ReactiveDB"))),
            new XElement("packageSource", new XAttribute("key", "nuget"), new XElement(nameof(package), new XAttribute("pattern", "*")))));
    config.Save(Path.Combine(root.FullName, "NuGet.Config"));
    foreach (var framework in new[] { "net10.0", "net11.0" })
    {
        foreach (var (start, end, imports) in groups)
        {
            var dir = Directory.CreateDirectory(Path.Combine(root.FullName, $"{framework}-{start + 1}"));
            var project = new XElement(
                "Project",
                new XAttribute("Sdk", "Microsoft.NET.Sdk"),
                new XElement(
                    "PropertyGroup",
                    new XElement("TargetFramework", framework),
                    new XElement("OutputType", "Exe"),
                    new XElement("ImplicitUsings", "enable"),
                    new XElement(nameof(Nullable), "enable")),
                new XElement("ItemGroup", new XElement("PackageReference", new XAttribute("Include", id), new XAttribute(nameof(Version), $"[{version}]"))));
            project.Save(Path.Combine(dir.FullName, "Sample.csproj"));
            await File.WriteAllTextAsync(
                Path.Combine(dir.FullName, "Program.cs"),
                imports + string.Join("\n", blocks[start..(end + 1)]));
            var info = new ProcessStartInfo("dotnet") { WorkingDirectory = dir.FullName };
            foreach (var arg in new[] { "build", "Sample.csproj", "-c", "Release", "-m:1", "-nr:false", "-warnaserror", "--packages", Path.Combine(root.FullName, "packages") })
            {
                info.ArgumentList.Add(arg);
            }

            using var process = Process.Start(info) ?? throw new InvalidOperationException("Could not start dotnet.");
            var status = await process.WaitForExitStatusAsync();
            if (status.Signal is not null || status.Canceled || status.ExitCode != 0)
            {
                throw new InvalidDataException($"README blocks {start + 1}-{end + 1} failed for {framework}.");
            }
        }

        await Console.Out.WriteLineAsync($"Compiled all {ExpectedCount} README blocks against {id} {version} for {framework}; no examples executed.");
    }
}
finally
{
    root.Delete(recursive: true);
}

namespace ReadmeSmoke
{
    /// <summary>README fence patterns.</summary>
    internal static partial class Patterns
    {
        /// <summary>Matches each C# fenced sample.</summary>
        /// <returns>The sample matcher.</returns>
        [GeneratedRegex(@"(?m)^\x60{3}csharp\n([\s\S]*?)^\x60{3}\s*$")]
        internal static partial Regex Blocks();
    }
}
