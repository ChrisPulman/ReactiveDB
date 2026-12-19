#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;
using System.Xml.Linq;

if (args is not [var solutionPath, "net10.0" or "net11.0"])
{
    throw new ArgumentException("Supply the .slnx path and either net10.0 or net11.0.");
}

var framework = args[1];

var solution = new FileInfo(solutionPath);

var projects = XDocument.Load(solution.FullName).Descendants("Project");

var checkedProjects = 0;

const string version = "5.6.2";

string[] analyzers = ["StyleSharp.Analyzers", "PerformanceSharp.Analyzers", "SecuritySharp.Analyzers"];

foreach (var entry in projects)
{
    var project = (string?)entry.Attribute(nameof(Path)) ?? throw new InvalidDataException("A solution project is missing its path.");
    var projectDirectory = Path.GetDirectoryName(Path.GetFullPath(project, solution.DirectoryName!))!;
    var assetsPath = Path.Combine(projectDirectory, "obj", "project.assets.json");
    await using var stream = File.OpenRead(assetsPath);
    using var assets = await JsonDocument.ParseAsync(stream);
    var dependencies = assets.RootElement.GetProperty("targets").GetProperty(framework);

    foreach (var analyzer in analyzers)
    {
        var prefix = $"{analyzer}/";
        var actual = new List<string>();
        foreach (var package in dependencies.EnumerateObject())
        {
            if (package.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && package.Value.GetProperty("type").ValueEquals("package"))
            {
                actual.Add(package.Name[prefix.Length..]);
            }
        }

        if (actual is not [version])
        {
            throw new InvalidDataException($"{project} ({framework}): expected {analyzer} {version}; resolved [{string.Join(", ", actual)}].");
        }
    }

    await Console.Out.WriteLineAsync($"{project} ({framework}): {string.Join(", ", analyzers)} resolved at {version}.");
    checkedProjects++;
}

if (checkedProjects == 0)
{
    throw new InvalidDataException($"No projects found in '{solution.FullName}'.");
}
