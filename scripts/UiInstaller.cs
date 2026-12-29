// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Verification;

/// <summary>Names of the Windows installers.</summary>
internal static class UiInstaller
{
    /// <summary>The version of the package that the tests upgrade from. It is older than every release.</summary>
    internal const string OlderVersion = "0.0.0-alpha.1";

    /// <summary>The file that only the older package has.</summary>
    internal const string OlderFile = "obsolete.txt";

    /// <summary>The key whose value names are the relative paths of the installed files. The application reads it.</summary>
    internal const string FilesKey = @"Software\ReactiveDB.UI";

    /// <summary>The entry in the list of installed applications.</summary>
    internal const string EntryKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\ReactiveDB.UI";

    /// <summary>The value of the entry that exists until the application has removed what its updates had added. The application deletes it.</summary>
    internal const string CleanupPending = "CleanupPending";

    /// <summary>Gets the runtime identifiers with an installer.</summary>
    internal static string[] Runtimes { get; } = Array.FindAll(UiRelease.Runtimes, UiRelease.IsWindows);

    /// <summary>Gets the file name of an installer.</summary>
    /// <param name="version">The release version.</param>
    /// <param name="runtime">The runtime identifier.</param>
    /// <returns>The asset name.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static string GetName(string version, string runtime) => Path.ChangeExtension(UiRelease.GetArchive(version, runtime), ".msi");

    /// <summary>Requires the installers of all Windows runtime identifiers and nothing else.</summary>
    /// <param name="directory">The directory.</param>
    /// <param name="version">The release version.</param>
    /// <exception cref="InvalidDataException">A file is missing, empty or unexpected.</exception>
    internal static void ValidateInventory(string directory, string version)
    {
        var missing = new HashSet<string>(Array.ConvertAll(Runtimes, runtime => GetName(version, runtime)), StringComparer.Ordinal);
        foreach (var file in new DirectoryInfo(directory).EnumerateFileSystemInfos())
        {
            if (file is not FileInfo { Length: > 0, LinkTarget: null } || !missing.Remove(file.Name))
            {
                throw new InvalidDataException($"Unexpected or empty installer '{file.Name}'.");
            }
        }

        if (missing.Count != 0)
        {
            throw new InvalidDataException($"Missing installers: {string.Join(", ", missing)}.");
        }
    }
}
