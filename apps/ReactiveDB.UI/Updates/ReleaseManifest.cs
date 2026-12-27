// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.UI.Updates;

/// <summary>Validates the signed manifest contract and asset names.</summary>
internal static class ReleaseManifest
{
    /// <summary>Maximum accepted compressed archive size.</summary>
    private const long ArchiveLimit = 2L * 1_024 * 1_024 * 1_024;

    /// <summary>Length of a hexadecimal SHA256 digest.</summary>
    private const int HashLength = 64;

    /// <summary>Checks a supported platform before constructing paths.</summary>
    /// <param name="rid">Runtime identifier.</param>
    /// <exception cref="ArgumentException">The platform is unsupported.</exception>
    internal static void ValidateRuntime(string rid)
    {
        if (rid is not ("win-x64" or "win-arm64" or "linux-x64" or "linux-arm64" or "osx-x64" or "osx-arm64"))
        {
            throw new ArgumentException("Unsupported runtime identifier.", nameof(rid));
        }
    }

    /// <summary>Constructs the archive name from validated inputs.</summary>
    /// <param name="version">Semantic version.</param>
    /// <param name="rid">Runtime identifier.</param>
    /// <returns>Archive filename.</returns>
    internal static string ArchiveName(string version, string rid) =>
        $"ReactiveDB.UI-{version}-{rid}{(rid.StartsWith("win-", StringComparison.Ordinal) ? ".zip" : ".tar.gz")}";

    /// <summary>Reads one matching platform entry from an authenticated manifest.</summary>
    /// <param name="bytes">Authenticated UTF8 manifest.</param>
    /// <param name="version">Expected version.</param>
    /// <param name="rid">Expected runtime.</param>
    /// <param name="assetName">Expected archive name.</param>
    /// <returns>Signed size and digest.</returns>
    /// <exception cref="IOException">The manifest violates the release contract.</exception>
    /// <exception cref="FileNotFoundException">The platform has not been published.</exception>
    internal static (long Size, string Hash) Read(byte[] bytes, string version, string rid, string assetName)
    {
        using var document = JsonDocument.Parse(bytes);
        var root = document.RootElement;
        if (root.GetProperty("schema").GetInt32() != 1 || root.GetProperty(nameof(version)).GetString() != version)
        {
            throw new IOException("Manifest version mismatch.");
        }

        (long Size, string Hash)? result = null;
        foreach (var file in root.GetProperty("files").EnumerateArray())
        {
            if (file.GetProperty(nameof(rid)).GetString() != rid)
            {
                continue;
            }

            if (result is not null)
            {
                throw new IOException("Duplicate platform manifest entry.");
            }

            result = ReadEntry(file, assetName);
        }

        return result ?? throw new FileNotFoundException("The signed release has no asset for this platform.", assetName);
    }

    /// <summary>Validates one matching manifest entry.</summary>
    /// <param name="file">Manifest entry.</param>
    /// <param name="assetName">Expected name.</param>
    /// <returns>Signed size and digest.</returns>
    /// <exception cref="IOException">The archive metadata is invalid.</exception>
    private static (long Size, string Hash) ReadEntry(JsonElement file, string assetName)
    {
        var hash = file.GetProperty("sha256").GetString();
        var size = file.GetProperty("size").GetInt64();
        if (file.GetProperty("name").GetString() != assetName || size is <= 0 or > ArchiveLimit || !ValidHash(hash))
        {
            throw new IOException("Invalid signed asset metadata.");
        }

        return (size, hash!);
    }

    /// <summary>Checks canonical lowercase SHA256 hexadecimal encoding.</summary>
    /// <param name="hash">Digest text.</param>
    /// <returns>Whether the digest encoding is valid.</returns>
    private static bool ValidHash(string? hash)
    {
        if (hash is null || hash.Length != HashLength)
        {
            return false;
        }

        foreach (var character in hash)
        {
            if (character is not (>= '0' and <= '9' or >= 'a' and <= 'f'))
            {
                return false;
            }
        }

        return true;
    }
}
