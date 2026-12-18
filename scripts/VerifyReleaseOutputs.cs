#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using System.Xml.Linq;

if (args is not [var directory, var version, var sourceSha] || !IsCommitSha(sourceSha))
{
    throw new ArgumentException("Specify the package directory, release version and full source commit SHA.");
}

foreach (var extension in new[] { "nupkg", "snupkg" })
{
    var name = $"ReactiveDB.{version}.{extension}";
    if (Path.GetFileName(name) != name)
    {
        throw new ArgumentException("Invalid release version.");
    }

    using var archive = ZipFile.OpenRead(Path.Combine(directory, name));

    using var manifest = archive.GetEntry("ReactiveDB.nuspec")?.Open()
        ?? throw new InvalidDataException($"Missing package metadata in {name}.");

    var package = XElement.Load(manifest);

    var ns = package.Name.Namespace;

    var metadata = package.Element(ns + "metadata");
    if (package.Name.LocalName != "package"
        || (string?)metadata?.Element(ns + "id") != "ReactiveDB"
        || (string?)metadata.Element(ns + "version") != version
        || !string.Equals((string?)metadata.Element(ns + "repository")?.Attribute("commit"), sourceSha, StringComparison.OrdinalIgnoreCase))
    {
        throw new InvalidDataException($"The package identity, version or source commit in {name} does not match the release candidate.");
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
