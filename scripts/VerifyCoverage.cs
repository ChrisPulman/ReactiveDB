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

await Console.Out.WriteLineAsync(CoverageGate.Verify(document, "ReactiveDB"));

await Console.Out.WriteLineAsync(CoverageGate.Verify(document, "ReactiveDB.Shell"));

foreach (var project in Directory.EnumerateFiles("src", "ReactiveDB.*.csproj", SearchOption.AllDirectories))
{
    await Console.Out.WriteLineAsync(CoverageGate.Verify(document, Path.GetFileNameWithoutExtension(project)));
}
