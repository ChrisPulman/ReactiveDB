// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
using ReactiveDB.UI.Platform;

namespace ReactiveDB.Verification;

/// <summary>Names of the application release and its manifest, as the updater of the application expects them.</summary>
internal static class UiRelease
{
    /// <summary>The start of every file name.</summary>
    private const string Product = "ReactiveDB.UI";

    /// <summary>The version of the manifest format.</summary>
    private const int Schema = 1;

    /// <summary>Gets the released runtime identifiers in the order of the manifest.</summary>
    internal static string[] Runtimes { get; } = ["win-x64", "win-arm64", "linux-x64", "linux-arm64", "osx-x64", "osx-arm64"];

    /// <summary>Determines whether a package is for Windows.</summary>
    /// <param name="runtime">The runtime identifier.</param>
    /// <returns>Whether the package is a ZIP archive with Authenticode signatures.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool IsWindows(string runtime) => runtime.StartsWith("win-", StringComparison.Ordinal);

    /// <summary>Gets the only folder at the root of an archive.</summary>
    /// <param name="runtime">The runtime identifier.</param>
    /// <returns>The folder name.</returns>
    internal static string GetFolder(string runtime) => IsMac(runtime) ? MacBundle.Name : "ReactiveDB";

    /// <summary>Gets the program inside an archive.</summary>
    /// <param name="runtime">The runtime identifier.</param>
    /// <returns>The entry name.</returns>
    internal static string GetExecutable(string runtime)
    {
        var folder = GetFolder(runtime);
        if (IsMac(runtime))
        {
            return $"{folder}/Contents/MacOS/{Product}";
        }

        return IsWindows(runtime) ? $"{folder}/{Product}.exe" : $"{folder}/{Product}";
    }

    /// <summary>Gets the file name of an archive.</summary>
    /// <param name="version">The release version.</param>
    /// <param name="runtime">The runtime identifier.</param>
    /// <returns>The asset name.</returns>
    internal static string GetArchive(string version, string runtime) => $"{Product}-{version}-{runtime}.{(IsWindows(runtime) ? "zip" : "tar.gz")}";

    /// <summary>Gets the file name of the manifest.</summary>
    /// <param name="version">The release version.</param>
    /// <returns>The asset name.</returns>
    internal static string GetManifest(string version) => $"{Product}-{version}-manifest.json";

    /// <summary>Gets the file name of the detached manifest signature.</summary>
    /// <param name="version">The release version.</param>
    /// <returns>The asset name.</returns>
    internal static string GetSignature(string version) => $"{GetManifest(version)}.p7s";

    /// <summary>Creates the manifest of the archives in a directory.</summary>
    /// <param name="directory">The directory with all archives.</param>
    /// <param name="version">The release version.</param>
    /// <returns>The exact manifest bytes.</returns>
    internal static byte[] CreateManifest(string directory, string version)
    {
        using var output = new MemoryStream();
        using (var writer = new Utf8JsonWriter(output))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schema", Schema);
            writer.WriteString("version", version);
            writer.WriteStartArray("files");
            foreach (var runtime in Runtimes)
            {
                var name = GetArchive(version, runtime);
                using var archive = File.OpenRead(Path.Combine(directory, name));
                writer.WriteStartObject();
                writer.WriteString("rid", runtime);
                writer.WriteString("name", name);
                writer.WriteNumber("size", archive.Length);
                writer.WriteString("sha256", Convert.ToHexStringLower(SHA256.HashData(archive)));
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return output.ToArray();
    }

    /// <summary>Requires the archives of all runtime identifiers and nothing else.</summary>
    /// <param name="directory">The directory.</param>
    /// <param name="version">The release version.</param>
    /// <param name="signed">Whether the manifest and its signature must exist too.</param>
    /// <exception cref="InvalidDataException">A file is missing, empty or unexpected.</exception>
    internal static void ValidateInventory(string directory, string version, bool signed)
    {
        var missing = new HashSet<string>(StringComparer.Ordinal);
        foreach (var runtime in Runtimes)
        {
            _ = missing.Add(GetArchive(version, runtime));
        }

        if (signed)
        {
            _ = missing.Add(GetManifest(version));
            _ = missing.Add(GetSignature(version));
        }

        foreach (var file in new DirectoryInfo(directory).EnumerateFileSystemInfos())
        {
            if (file is not FileInfo { Length: > 0, LinkTarget: null } || !missing.Remove(file.Name))
            {
                throw new InvalidDataException($"Unexpected or empty application file '{file.Name}'.");
            }
        }

        if (missing.Count != 0)
        {
            throw new InvalidDataException($"Missing application files: {string.Join(", ", missing)}.");
        }
    }

    /// <summary>Determines whether a package is for macOS.</summary>
    /// <param name="runtime">The runtime identifier.</param>
    /// <returns>Whether the package is an application bundle.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsMac(string runtime) => runtime.StartsWith("osx-", StringComparison.Ordinal);
}
