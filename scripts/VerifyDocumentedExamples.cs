#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:property TreatWarningsAsErrors=true

using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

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
    var library = Path.Combine(repository, "src", "ReactiveDB", "ReactiveDB.csproj");
    await RunAsync("pack", library, "-c", "Release", "--no-build", Strict, "-o", feed);
    if (Directory.GetFiles(feed, "ReactiveDB.*.nupkg") is not [var package])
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
    var solution = new XElement("Solution");
    var compiled = 0;
    var skipped = 0;
    var fencePattern = new Regex("^ {0,3}(`{3,}|~{3,})(.*)$", RegexOptions.NonBacktracking);
    string[] documents = [Path.Combine(repository, "README.md"), .. Directory.GetFiles(Path.Combine(repository, "docs"), "*.md")];
    Array.Sort(documents, StringComparer.Ordinal);
    foreach (var document in documents)
    {
        var relativePath = Path.GetRelativePath(repository, document);
        var fence = string.Empty;
        var openingLine = 0;
        var isCSharp = false;
        string? reason = null;
        var source = new StringBuilder();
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
                isCSharp = parts is [var language, ..]
                    && language.ToUpperInvariant() is "CSHARP" or "CS" or "C#";
                reason = null;
                if (isCSharp && parts is [_, var annotation])
                {
                    const string fragmentPrefix = "fragment:";
                    if (!annotation.StartsWith(fragmentPrefix, StringComparison.Ordinal)
                        || (reason = annotation[fragmentPrefix.Length..].Trim()).Length == 0)
                    {
                        throw new InvalidDataException($"{relativePath}:{lineNumber}: use 'csharp' or 'csharp fragment: <reason>'.");
                    }
                }

                _ = source.Clear();
            }
            else if (marker.Length >= fence.Length && marker[0] == fence[0] && info.Length == 0)
            {
                fence = string.Empty;
                if (isCSharp && reason is not null)
                {
                    await Console.Out.WriteLineAsync($"Excluded fragment {relativePath}:{openingLine}: {reason}");
                    skipped++;
                }
                else if (isCSharp)
                {
                    compiled++;
                    var name = $"Example{compiled}";
                    var directory = Directory.CreateDirectory(Path.Combine(root.FullName, name));
                    await File.WriteAllTextAsync(Path.Combine(directory.FullName, $"{name}.csproj"), $"""
                        <Project Sdk="Microsoft.NET.Sdk">
                          <PropertyGroup>
                            <TargetFramework>{framework}</TargetFramework>
                            <OutputType>Exe</OutputType>
                            <ImplicitUsings>enable</ImplicitUsings>
                            <Nullable>enable</Nullable>
                            <IsAotCompatible>true</IsAotCompatible>
                          </PropertyGroup>
                          <ItemGroup>
                            <PackageReference Include="ReactiveDB" Version="[{version}]" />
                          </ItemGroup>
                        </Project>
                        """);
                    var mappedSource = $"#line {openingLine + 1} \"{document.Replace('\\', '/')}\"{Environment.NewLine}{source}";
                    await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Program.cs"), mappedSource);
                    solution.Add(new XElement("Project", new XAttribute(nameof(Path), $"{name}/{name}.csproj")));
                }
            }
            else if (isCSharp && reason is null)
            {
                _ = source.AppendLine(line);
            }
        }

        if (fence.Length > 0 && isCSharp)
        {
            throw new InvalidDataException($"{relativePath}:{openingLine}: unclosed C# fence.");
        }
    }

    if (!solution.HasElements)
    {
        throw new InvalidDataException("No standalone C# examples found in README.md or docs/*.md.");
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
            <packageSource key="local"><package pattern="ReactiveDB" /></packageSource>
            <packageSource key="nuget"><package pattern="*" /></packageSource>
          </packageSourceMapping>
        </configuration>
        """);
    await RunAsync("restore", SolutionFile, "--configfile", "NuGet.Config", "--packages", "packages", Strict);
    await RunAsync("build", SolutionFile, "-c", "Release", "--no-restore", "--disable-build-servers", "-m:2", Strict);
    await Console.Out.WriteLineAsync($"Compiled {compiled} standalone examples against ReactiveDB {version} on {framework}; excluded {skipped} documented fragments.");
}
finally
{
    root.Delete(recursive: true);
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
