#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

if (args is not [var directory, var version])
{
    throw new ArgumentException("Specify the package directory and release version.");
}

foreach (var extension in new[] { "nupkg", "snupkg" })
{
    var name = $"ReactiveDB.{version}.{extension}";
    if (Path.GetFileName(name) != name)
    {
        throw new ArgumentException("Invalid release version.");
    }

    using var archive = ZipFile.OpenRead(Path.Combine(directory, name));
    if (archive.GetEntry("ReactiveDB.nuspec") is null)
    {
        throw new InvalidDataException("Missing package metadata.");
    }

    foreach (var framework in new[] { "net10.0", "net11.0" })
    {
        var assembly = extension == "nupkg" ? "ReactiveDB.dll" : "ReactiveDB.pdb";
        if (archive.GetEntry($"lib/{framework}/{assembly}") is not { Length: > 0 })
        {
            throw new InvalidDataException($"Missing {framework} package content.");
        }
    }
}
