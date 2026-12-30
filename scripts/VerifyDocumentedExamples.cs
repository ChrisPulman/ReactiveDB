#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:property TreatWarningsAsErrors=true

#:include DirectoryCleanup.cs

using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

const string Configuration = "Release";

const string Strict = "-warnaserror";

const string SolutionFile = "Examples.slnx";

if (args is not [("net10.0" or "net11.0") and var framework])
{
    const int InvalidArguments = 2;
    await Console.Error.WriteLineAsync("Specify net10.0 or net11.0.");
    return InvalidArguments;
}

var repository = GetRepository();

var root = Directory.CreateTempSubdirectory("reactivedb-examples-");

if (root.Parent?.FullName != Path.TrimEndingDirectorySeparator(Path.GetTempPath())
    || !root.Name.StartsWith("reactivedb-examples-", StringComparison.Ordinal))
{
    throw new InvalidOperationException("Unexpected temporary directory.");
}

try
{
    var feed = Path.Combine(root.FullName, "feed");
    var sourceSolution = Path.Combine(repository, "ReactiveDB.slnx");
    await RunAsync("pack", sourceSolution, "-c", Configuration, "--no-build", Strict, $"-p:PackageOutputPath={feed}");
    var packages = Directory.GetFiles(feed, "ReactiveDB.*.nupkg");
    if (Array.FindAll(packages, static path => char.IsAsciiDigit(Path.GetFileName(path)["ReactiveDB.".Length])) is not [var package])
    {
        throw new InvalidDataException("Expected one locally built ReactiveDB package.");
    }

    await using (var archive = await ZipFile.OpenReadAsync(package))
    {
        if (archive.GetEntry($"lib/{framework}/ReactiveDB.dll") is null)
        {
            throw new InvalidDataException($"The package has no ReactiveDB assembly for {framework}.");
        }
    }

    var version = Path.GetFileNameWithoutExtension(package)["ReactiveDB.".Length..];
    var optionalReferences = new StringBuilder();
    foreach (var adapter in Directory.EnumerateFiles(Path.Combine(repository, "src"), "ReactiveDB.*.csproj", SearchOption.AllDirectories))
    {
        var id = Path.GetFileNameWithoutExtension(adapter);
        _ = optionalReferences.AppendLine($"<PackageReference Include=\"{id}\" Version=\"[{version}]\" />");
    }

    var libraries = new HashSet<StringBuilder>();
    var solution = new XElement("Solution");
    var projects = new List<StringBuilder>();
    var blockCount = 0;
    var fencePattern = new Regex("^ {0,3}(`{3,}|~{3,})(.*)$", RegexOptions.NonBacktracking);
    string[] documents = [Path.Combine(repository, "README.md"), .. Directory.GetFiles(Path.Combine(repository, "docs"), "*.md")];
    Array.Sort(documents, StringComparer.Ordinal);
    foreach (var document in documents)
    {
        var relativePath = Path.GetRelativePath(repository, document);
        var fence = string.Empty;
        var openingLine = 0;
        var groups = new Dictionary<string, StringBuilder>(StringComparer.Ordinal);
        StringBuilder? project = null;
        var lineNumber = 0;
        await foreach (var line in File.ReadLinesAsync(document))
        {
            lineNumber++;
            var match = fencePattern.Match(line);
            var marker = match.Groups[1].Value;
            var info = match.Groups[2].Value.Trim();
            if (fence.Length == 0)
            {
                if (!match.Success || (marker[0] == '`' && info.Contains('`', StringComparison.Ordinal)))
                {
                    continue;
                }

                fence = marker;
                openingLine = lineNumber;
                const int LanguageAndAnnotation = 2;
                var parts = info.Split([' ', '\t'], LanguageAndAnnotation, StringSplitOptions.RemoveEmptyEntries);
                if (parts is [var language, ..] && language.ToUpperInvariant() is "CSHARP" or "CS" or "C#")
                {
                    blockCount++;
                    if (parts.Length == 1)
                    {
                        project = new();
                        projects.Add(project);
                    }
                    else
                    {
                        const int DirectiveAndName = 2;
                        var directive = parts[1].Split([' ', '\t'], DirectiveAndName, StringSplitOptions.RemoveEmptyEntries);
                        if (directive is ["example:", var name] && groups.TryAdd(name, new()))
                        {
                            project = groups[name];
                            projects.Add(project);
                        }
                        else if (directive is ["continue:", var parent] && groups.TryGetValue(parent, out var existing))
                        {
                            project = existing;
                        }
                        else
                        {
                            throw new InvalidDataException($"{relativePath}:{lineNumber}: expected 'csharp', 'csharp example: <new name>', or 'csharp continue: <previous name>'.");
                        }
                    }

                    if (Path.GetFileName(document) is "LiveDatabases.md" or "LiveMetadata.md" or "OptionalFileReaders.md" or "AvroInterchange.md" or "ExcelInterchange.md"
                        or "OrcInterchange.md" or "IcebergHistory.md" or "DeltaLakeHistory.md" or "DeltaLakePartitions.md" or "SqliteAccess.md" or "HttpObjects.md" or "SqlIntegration.md"
                        or "BrowserStorage.md" or "DistributedSync.md" or "PagedDatabase.md" or "WebSocketLinks.md")
                    {
                        _ = libraries.Add(project);
                    }

                    _ = project.AppendLine($"#line {openingLine + 1} \"{document.Replace('\\', '/')}\"");
                }
            }
            else if (marker.Length >= fence.Length && marker[0] == fence[0] && info.Length == 0)
            {
                fence = string.Empty;
                project = null;
            }
            else if (project is not null)
            {
                _ = project.AppendLine(line);
            }
        }

        if (project is not null)
        {
            throw new InvalidDataException($"{relativePath}:{openingLine}: unclosed C# fence.");
        }
    }

    if (projects.Count == 0)
    {
        throw new InvalidDataException("No C# examples found in README.md or docs/*.md.");
    }

    // Compile as external consumers even when the temporary directory is inside the checkout.
    foreach (var import in new[] { "Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props" })
    {
        await File.WriteAllTextAsync(Path.Combine(root.FullName, import), "<Project />");
    }

    await File.WriteAllTextAsync(Path.Combine(root.FullName, ".editorconfig"), "root = true\n");

    for (var index = 0; index < projects.Count; index++)
    {
        var isLibrary = libraries.Contains(projects[index]);
        var name = $"Example{index + 1}";
        var directory = Directory.CreateDirectory(Path.Combine(root.FullName, name));
        await File.WriteAllTextAsync(Path.Combine(directory.FullName, $"{name}.csproj"), $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>{framework}</TargetFramework>
                <OutputType>{(isLibrary ? "Library" : "Exe")}</OutputType>
                <ImplicitUsings>enable</ImplicitUsings>
                <Nullable>enable</Nullable>
                <IsAotCompatible>true</IsAotCompatible>
              </PropertyGroup>
              <ItemGroup>
                <PackageReference Include="ReactiveDB" Version="[{version}]" />
                {(isLibrary ? optionalReferences.ToString() : string.Empty)}
              </ItemGroup>
            </Project>
            """);
        await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Program.cs"), projects[index].ToString());
        solution.Add(new XElement("Project", new XAttribute(nameof(Path), $"{name}/{name}.csproj")));
    }

    await File.WriteAllTextAsync(Path.Combine(root.FullName, SolutionFile), solution.ToString());
    await File.WriteAllTextAsync(Path.Combine(root.FullName, "NuGet.Config"), """
        <configuration>
          <packageSources>
            <clear />
            <add key="local" value="./feed" />
            <add key="nuget" value="https://api.nuget.org/v3/index.json" />
          </packageSources>
          <packageSourceMapping>
            <packageSource key="local"><package pattern="ReactiveDB" /><package pattern="ReactiveDB.*" /></packageSource>
            <packageSource key="nuget"><package pattern="*" /></packageSource>
          </packageSourceMapping>
        </configuration>
        """);
    await RunAsync("restore", SolutionFile, "--configfile", "NuGet.Config", "--packages", "packages", Strict);
    await RunAsync("build", SolutionFile, "-c", Configuration, "--no-restore", "--disable-build-servers", "-m:2", Strict);
    await Console.Out.WriteLineAsync($"Compiled all {blockCount} C# blocks as {projects.Count} programs against ReactiveDB {version} on {framework}.");
}
finally
{
    await ReactiveDB.Verification.DirectoryCleanup.DeleteAsync(root);
}

return 0;

static string GetRepository([CallerFilePath] string path = "") =>
    Directory.GetParent(path)!.Parent!.FullName;

async Task RunAsync(params string[] arguments)
{
    var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, WorkingDirectory = root.FullName };
    start.Environment["MSBUILDDISABLENODEREUSE"] = "1";
    foreach (var argument in arguments)
    {
        start.ArgumentList.Add(argument);
    }

    using var process = Process.Start(start) ?? throw new InvalidOperationException("Unable to start dotnet.");
    var status = await process.WaitForExitStatusAsync();
    if (status.Signal is not null || status.Canceled || status.ExitCode != 0)
    {
        throw new InvalidOperationException($"dotnet {arguments[0]} failed with status {status}.");
    }
}
