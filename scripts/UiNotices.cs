// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using System.Text.Json;
using System.Xml.Linq;

namespace ReactiveDB.Verification;

/// <summary>Collects licences before the publish job discards the restore graph and package cache.</summary>
internal static class UiNotices
{
    /// <summary>Includes managed inputs to Native AOT even when no separate DLL survives publication.</summary>
    /// <param name="repository">Source checkout.</param>
    /// <param name="runtime">Published runtime identifier.</param>
    /// <returns>The complete notices with stable ordering and line endings.</returns>
    internal static string Create(string repository, string runtime)
    {
        var assets = Path.Combine(repository, "apps", "ReactiveDB.UI", "obj", "project.assets.json");
        using var document = JsonDocument.Parse(File.ReadAllBytes(assets));
        var root = document.RootElement;
        var folders = root.GetProperty("packageFolders");
        var target = root.GetProperty("targets").GetProperty($"net11.0/{runtime}");
        var output = new StringBuilder($"ReactiveDB third-party notices ({runtime})\n");
        var texts = Path.Combine(repository, "scripts", "licenses");
        var packages = new List<JsonProperty>(target.EnumerateObject());
        packages.Sort(static (left, right) => string.CompareOrdinal(left.Name, right.Name));
        foreach (var item in packages)
        {
            if (item.Value.GetProperty("type").GetString() != "package"
                || !(HasFiles(item.Value, "runtime") || HasFiles(item.Value, "native") || HasFiles(item.Value, "resource")))
            {
                continue;
            }

            var library = root.GetProperty("libraries").GetProperty(item.Name);
            var directory = Locate(folders, library.GetProperty("path").GetString()!);
            var inventory = new List<string>();
            foreach (var file in library.GetProperty("files").EnumerateArray())
            {
                inventory.Add(file.GetString()!);
            }

            AppendPackage(output, directory, inventory, texts);
        }

        // Runtime packs are downloads, not libraries in the target graph.
        var pack = $"Microsoft.NETCore.App.Runtime.NativeAOT.{runtime}";
        var downloads = root.GetProperty("project").GetProperty("frameworks").GetProperty("net11.0").GetProperty("downloadDependencies");
        var dependency = FindPack(downloads, pack);
        var version = dependency.GetProperty("version").GetString()!.Trim('[', ']').Split(',')[0];
        var path = Locate(folders, Path.Combine(pack.ToLowerInvariant(), version));
        AppendPackage(output, path, ["LICENSE.TXT", "THIRD-PARTY-NOTICES.TXT"], texts);
        _ = output.AppendLine().AppendLine(Read(Path.Combine(repository, "src", "ReactiveDB", "THIRD-PARTY-NOTICES.txt")));
        return output.ToString().ReplaceLineEndings("\n");
    }

    /// <summary>Finds the pinned runtime download.</summary>
    /// <param name="downloads">Framework downloads.</param>
    /// <param name="pack">Expected pack name.</param>
    /// <returns>The matching download.</returns>
    /// <exception cref="InvalidDataException">The pack was not restored.</exception>
    private static JsonElement FindPack(JsonElement downloads, string pack)
    {
        foreach (var entry in downloads.EnumerateArray())
        {
            if (entry.GetProperty("name").GetString() == pack)
            {
                return entry;
            }
        }

        throw new InvalidDataException($"Missing runtime pack {pack}.");
    }

    /// <summary>Ignores NuGet's empty groups for other platforms.</summary>
    /// <param name="package">Target entry.</param>
    /// <param name="group">Asset type.</param>
    /// <returns>Whether the group supplies files.</returns>
    private static bool HasFiles(JsonElement package, string group)
    {
        if (!package.TryGetProperty(group, out var files))
        {
            return false;
        }

        foreach (var file in files.EnumerateObject())
        {
            if (Path.GetFileName(file.Name) != "_._")
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Uses restore order, including fallback package folders.</summary>
    /// <param name="folders">Package roots.</param>
    /// <param name="relative">Restored library path.</param>
    /// <returns>Package directory.</returns>
    /// <exception cref="DirectoryNotFoundException">The package is missing.</exception>
    private static string Locate(JsonElement folders, string relative)
    {
        foreach (var folder in folders.EnumerateObject())
        {
            var path = Path.Combine(folder.Name, relative);
            if (Directory.Exists(path))
            {
                return path;
            }
        }

        throw new DirectoryNotFoundException($"Missing restored package {relative}.");
    }

    /// <summary>Reads metadata and supplements package files with standard texts.</summary>
    /// <param name="output">Collected notices.</param>
    /// <param name="directory">Restored package.</param>
    /// <param name="files">Package inventory.</param>
    /// <param name="texts">Standard licences.</param>
    private static void AppendPackage(StringBuilder output, string directory, List<string> files, string texts)
    {
        var package = XElement.Load(Path.Combine(directory, $"{Directory.GetParent(directory)!.Name}.nuspec"));
        var ns = package.Name.Namespace;
        var metadata = package.Element(ns + "metadata")!;
        var id = metadata.Element(ns + "id")!.Value;
        var licence = metadata.Element(ns + "license");
        var copyright = metadata.Element(ns + "copyright")?.Value;
        var url = metadata.Element(ns + "projectUrl")?.Value ?? (string?)metadata.Element(ns + "repository")?.Attribute("url");
        _ = output.AppendLine().AppendLine($"=== {id} {metadata.Element(ns + "version")!.Value} ===")
            .AppendLine(copyright).AppendLine(url).AppendLine((string?)licence);

        var declared = (string?)licence?.Attribute("type") == "file" ? licence.Value : null;
        if (!AppendFiles(output, directory, files, declared))
        {
            _ = output.AppendLine(Standard(texts, id, (string?)licence, copyright, url));
        }

        if (id == "Avalonia.Fonts.Inter")
        {
            _ = output.AppendLine(Read(Path.Combine(texts, "Inter.txt")));
        }
    }

    /// <summary>Includes the declared licence and bundled upstream notices.</summary>
    /// <param name="output">Collected notices.</param>
    /// <param name="directory">Restored package.</param>
    /// <param name="files">Package inventory.</param>
    /// <param name="declared">Licence file from the manifest.</param>
    /// <returns>Whether a licence was included.</returns>
    /// <exception cref="InvalidDataException">The declared file is absent from the package.</exception>
    private static bool AppendFiles(StringBuilder output, string directory, List<string> files, string? declared)
    {
        if (declared is not null && !files.Contains(declared))
        {
            throw new InvalidDataException($"Missing declared licence {declared} in {directory}.");
        }

        var found = false;
        files.Sort(StringComparer.Ordinal);
        foreach (var file in files)
        {
            if (!IsText(file, declared))
            {
                continue;
            }

            var name = Path.GetFileNameWithoutExtension(file).ToUpperInvariant();
            var isLicence = file == declared || name is "LICENSE" or "LICENCE" or "COPYING";
            if (!isLicence && !name.Contains("NOTICE", StringComparison.Ordinal))
            {
                continue;
            }

            _ = output.AppendLine(Read(Path.Combine(directory, file)));
            found |= isLicence;
        }

        return found;
    }

    /// <summary>Excludes binaries that happen to have notice-like names.</summary>
    /// <param name="file">Package entry.</param>
    /// <param name="declared">Licence file from the manifest.</param>
    /// <returns>Whether the file can supply supplemental text.</returns>
    private static bool IsText(string file, string? declared) =>
        file == declared || Path.GetExtension(file).ToUpperInvariant() is "" or ".TXT" or ".MD";

    /// <summary>Resolves supported licence expressions offline.</summary>
    /// <param name="texts">Standard licences.</param>
    /// <param name="id">Package name.</param>
    /// <param name="expression">Manifest licence.</param>
    /// <param name="copyright">Copyright holder.</param>
    /// <param name="url">Project URL.</param>
    /// <returns>Full licence text.</returns>
    /// <exception cref="InvalidDataException">The licence or attribution is unknown.</exception>
    private static string Standard(string texts, string id, string? expression, string? copyright, string? url)
    {
        if (expression is not ("MIT" or "Apache-2.0" or "PostgreSQL") || string.IsNullOrWhiteSpace(copyright) || string.IsNullOrWhiteSpace(url))
        {
            throw new InvalidDataException($"Missing licence text or attribution for {id} ({expression}).");
        }

        return Read(Path.Combine(texts, $"{expression}.txt"))
            .Replace("Copyright (c) <year> <copyright holders>", copyright, StringComparison.Ordinal);
    }

    /// <summary>Rejects an empty licence or notice.</summary>
    /// <param name="file">Text path.</param>
    /// <returns>Nonempty text.</returns>
    /// <exception cref="InvalidDataException">The text is empty.</exception>
    private static string Read(string file)
    {
        var text = File.ReadAllText(file).Trim();
        return text.Length == 0 ? throw new InvalidDataException($"Empty licence or notice in {file}.") : text;
    }
}
