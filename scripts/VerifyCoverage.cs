#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:include CoverageGate.cs

using System.Xml;
using ReactiveDB.Verification;

const int maximumArguments = 2;

if (args.Length is < 1 or > maximumArguments)
{
    throw new ArgumentException("Supply the coverage report path and optional project name.");
}

if (args.Length == maximumArguments)
{
    await Console.Out.WriteLineAsync(CoverageGate.Verify(args[0], args[1]));
    return;
}

var document = new XmlDocument { XmlResolver = null };

document.Load(args[0]);

var projects = new List<string> { "ReactiveDB", "ReactiveDB.Shell" };

foreach (var path in Directory.EnumerateFiles("src", "ReactiveDB.*.csproj", SearchOption.AllDirectories))
{
    projects.Add(Path.GetFileNameWithoutExtension(path));
}

projects.Sort(StringComparer.Ordinal);

var failures = new List<string>();

foreach (var name in projects)
{
    try
    {
        await Console.Out.WriteLineAsync(CoverageGate.Verify(document, name));
    }
    catch (InvalidDataException error)
    {
        failures.Add($"{name}: {error.Message}");
    }
}

if (failures.Count > 0)
{
    throw new InvalidDataException(string.Join(Environment.NewLine, failures));
}
