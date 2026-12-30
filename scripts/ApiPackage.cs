// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using System.Xml.Linq;

namespace ReactiveDB.Verification;

/// <summary>Finds and validates package archives for the API comparison.</summary>
internal static class ApiPackage
{
    /// <summary>Finds the single archive of an exact package ID. Longer IDs share its prefix.</summary>
    /// <param name="directory">Directory to search.</param>
    /// <param name="id">Package ID.</param>
    /// <returns>The archive, or null.</returns>
    /// <exception cref="InvalidDataException">Several archives have the ID.</exception>
    internal static string? Find(string directory, string id)
    {
        string? found = null;
        foreach (var path in Directory.EnumerateFiles(Path.GetFullPath(directory), $"{id}.*.nupkg"))
        {
            if (!char.IsAsciiDigit(Path.GetFileName(path)[id.Length + 1]))
            {
                continue;
            }

            found = found is null ? path : throw new InvalidDataException($"Expected one package of {id} in {directory}.");
        }

        return found;
    }

    /// <summary>Validates a local archive and requires both supported framework contracts.</summary>
    /// <param name="path">Archive path.</param>
    /// <returns>The package ID.</returns>
    /// <exception cref="ArgumentException">The file is not an existing archive.</exception>
    /// <exception cref="InvalidDataException">A framework contract or the package ID is missing.</exception>
    internal static string Validate(string path)
    {
        if (!File.Exists(path) || !string.Equals(Path.GetExtension(path), ".nupkg", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Supply an existing local .nupkg file.");
        }

        using var package = ZipFile.OpenRead(path);
        foreach (var framework in new[] { "net10.0", "net11.0" })
        {
            if (!HasAssembly(package, framework))
            {
                throw new InvalidDataException($"Package {path} must contain an assembly for {framework}.");
            }
        }

        return ReadIdentity(package);
    }

    /// <summary>Reads the NuGet package identity without loading assemblies.</summary>
    /// <param name="package">Open archive.</param>
    /// <returns>The package ID.</returns>
    /// <exception cref="InvalidDataException">The ID is missing.</exception>
    private static string ReadIdentity(ZipArchive package)
    {
        using var specificationStream = GetSpecification(package).Open();
        var document = XDocument.Load(specificationStream);
        var xmlNamespace = document.Root?.Name.Namespace ?? XNamespace.None;
        var id = document.Root?.Element(xmlNamespace + "metadata")?.Element(xmlNamespace + "id")?.Value;
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new InvalidDataException("Package ID is missing.");
        }

        return id;
    }

    /// <summary>Requires a single root package specification.</summary>
    /// <param name="package">Open archive.</param>
    /// <returns>The specification entry.</returns>
    /// <exception cref="InvalidDataException">The specification is missing or ambiguous.</exception>
    private static ZipArchiveEntry GetSpecification(ZipArchive package)
    {
        ZipArchiveEntry? specification = null;
        foreach (var entry in package.Entries)
        {
            if (entry.FullName.Contains('/') || !entry.FullName.EndsWith(".nuspec", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (specification is not null)
            {
                throw new InvalidDataException("Expected one root package specification.");
            }

            specification = entry;
        }

        return specification ?? throw new InvalidDataException("Package specification is missing.");
    }

    /// <summary>Finds a contract assembly. Nested or unrelated framework assets do not count.</summary>
    /// <param name="package">Open archive.</param>
    /// <param name="framework">Target framework.</param>
    /// <returns>Whether the framework has an assembly.</returns>
    private static bool HasAssembly(ZipArchive package, string framework)
    {
        foreach (var entry in package.Entries)
        {
            if (entry.FullName.Split('/') is not ["lib" or "ref", var target, var assembly])
            {
                continue;
            }

            if (!string.Equals(target, framework, StringComparison.Ordinal) || !assembly.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            return true;
        }

        return false;
    }
}
