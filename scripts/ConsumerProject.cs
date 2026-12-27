// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Verification;

/// <summary>Prepares an isolated project and local feed for package verification.</summary>
internal static class ConsumerProject
{
    /// <summary>Prevents the consumer from inheriting a parent repository's MSBuild configuration.</summary>
    /// <param name="root">Temporary consumer project directory.</param>
    /// <param name="path">Compiler-supplied path of this file.</param>
    /// <returns>Completion of the import writes.</returns>
    internal static async Task IsolateAsync(string root, [CallerFilePath] string path = "")
    {
        foreach (var import in new[] { "Directory.Build.props", "Directory.Packages.props" })
        {
            await File.WriteAllTextAsync(Path.Combine(root, import), "<Project />");
        }

        var repository = Directory.GetParent(path)!.Parent!.FullName;
        File.Copy(Path.Combine(repository, "eng", "AppleSymbols.targets"), Path.Combine(root, "Directory.Build.targets"));
    }

    /// <summary>Deletes the consumer, waiting while Windows still scans or closes the executable that just ran.</summary>
    /// <param name="root">Temporary consumer project directory.</param>
    /// <returns>Completion of the deletion.</returns>
    internal static async Task DeleteAsync(DirectoryInfo root)
    {
        const int retries = 20;
        const int delayMilliseconds = 500;
        for (var retry = 0; retry < retries; retry++)
        {
            try
            {
                root.Delete(recursive: true);
                return;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                await Task.Delay(delayMilliseconds);
            }
        }

        root.Delete(recursive: true);
    }

    /// <summary>Copies an existing package or complete release set into the private feed.</summary>
    /// <param name="input">Package file or release directory.</param>
    /// <param name="version">Expected package version.</param>
    /// <param name="feed">Private feed directory.</param>
    /// <param name="ids">Expected package identifiers for a release set.</param>
    /// <exception cref="InvalidDataException">The supplied package has the wrong name or is missing.</exception>
    internal static void CopyPackages(string input, string version, string feed, string[]? ids)
    {
        var supplied = Path.GetFullPath(input);
        _ = Directory.CreateDirectory(feed);
        if (ids is not null)
        {
            ReleasePackages.Validate(supplied, version);
            foreach (var id in ids)
            {
                var name = $"{id}.{version}.nupkg";
                File.Copy(Path.Combine(supplied, name), Path.Combine(feed, name));
            }

            return;
        }

        var filename = Path.GetFileName(supplied);
        if (!File.Exists(supplied) || !string.Equals(filename, $"ReactiveDB.{version}.nupkg", StringComparison.Ordinal))
        {
            throw new InvalidDataException("Expected an existing package matching the supplied version.");
        }

        File.Copy(supplied, Path.Combine(feed, filename));
    }
}
