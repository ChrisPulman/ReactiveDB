// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Versioning;

namespace ReactiveDB.Verification;

/// <summary>What a Windows installer contains.</summary>
/// <param name="ProductVersion">The version that Windows Installer compares.</param>
/// <param name="DisplayVersion">The version that Windows shows.</param>
/// <param name="Template">The processor and the languages.</param>
/// <param name="Files">The files by their path below the installation folder.</param>
internal sealed record UiInstallerContent(string ProductVersion, string DisplayVersion, string Template, Dictionary<string, byte[]> Files)
{
    /// <summary>Reads an installer without installing it, also one for another processor.</summary>
    /// <param name="path">The installer.</param>
    /// <returns>The content.</returns>
    /// <exception cref="InvalidDataException">The installer has another structure than <c>Package.wxs</c> describes.</exception>
    [SupportedOSPlatform("windows")]
    internal static async Task<UiInstallerContent> ReadAsync(string path)
    {
        const int columns = 3;
        using var database = new UiInstallerDatabase(path);
        var work = Directory.CreateTempSubdirectory("reactivedb-ui-cabinet-");
        try
        {
            if (database.Read("SELECT `Cabinet` FROM `Media`", 1) is not [[['#', .. var cabinet]]])
            {
                throw new InvalidDataException("Expected one embedded cabinet.");
            }

            var archive = Path.Combine(work.FullName, "files.cab");
            await File.WriteAllBytesAsync(archive, database.ReadStream($"SELECT `Data` FROM `_Streams` WHERE `Name`='{cabinet}'"));
            var extracted = work.CreateSubdirectory("files").FullName;
            _ = await ReleaseSignatures.RunAsync(Path.Combine(Environment.SystemDirectory, "expand.exe"), null, "-F:*", archive, extracted);

            var folders = new Dictionary<string, (string Parent, string Name)>(StringComparer.Ordinal);
            foreach (var row in database.Read("SELECT `Directory`, `Directory_Parent`, `DefaultDir` FROM `Directory`", columns))
            {
                folders.Add(row[0], (row[1], GetLongName(row[^1])));
            }

            var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (var row in database.Read("SELECT `File`.`File`, `File`.`FileName`, `Component`.`Directory_` FROM `File`, `Component` WHERE `File`.`Component_`=`Component`.`Component`", columns))
            {
                files.Add(GetFolder(folders, row[^1]) + GetLongName(row[1]), await File.ReadAllBytesAsync(Path.Combine(extracted, row[0])));
            }

            return Directory.GetFiles(extracted).Length == files.Count
                ? new(ReadProperty(database, nameof(ProductVersion)), ReadDisplayVersion(database), database.ReadTemplate(), files)
                : throw new InvalidDataException("The cabinet has files that are not installed.");
        }
        finally
        {
            await DirectoryCleanup.DeleteAsync(work);
        }
    }

    /// <summary>Requires exactly the files of an application archive.</summary>
    /// <param name="expected">The files of the archive.</param>
    /// <param name="runtime">The runtime identifier.</param>
    /// <exception cref="InvalidDataException">A file is missing, additional or different.</exception>
    internal void RequireFiles(List<UiFile> expected, string runtime)
    {
        var folder = $"{UiRelease.GetFolder(runtime)}/";
        UiArchive.RequireNotices(expected, runtime);
        foreach (var file in expected)
        {
            if (!Files.TryGetValue(file.Name[folder.Length..], out var content) || !content.AsSpan().SequenceEqual(file.Content))
            {
                throw new InvalidDataException($"The installer for {runtime} does not contain the released '{file.Name}'.");
            }
        }

        if (Files.Count != expected.Count)
        {
            throw new InvalidDataException($"The installer for {runtime} has {Files.Count} files instead of {expected.Count}.");
        }
    }

    /// <summary>Gets the path of a folder below the installation folder.</summary>
    /// <param name="folders">All folders.</param>
    /// <param name="id">The folder.</param>
    /// <returns>The path with a final slash, or nothing for the installation folder.</returns>
    /// <exception cref="InvalidDataException">The folder is somewhere else.</exception>
    private static string GetFolder(Dictionary<string, (string Parent, string Name)> folders, string id)
    {
        var path = string.Empty;
        while (id != "INSTALLFOLDER")
        {
            if (!folders.TryGetValue(id, out var folder))
            {
                throw new InvalidDataException("The installer puts a file outside its folder.");
            }

            path = $"{folder.Name}/{path}";
            id = folder.Parent;
        }

        return path;
    }

    /// <summary>Selects the long form of a name.</summary>
    /// <param name="name">The name, which can have a short form before it.</param>
    /// <returns>The long name.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static string GetLongName(string name) => name[(name.IndexOf('|', StringComparison.Ordinal) + 1)..];

    /// <summary>Reads a property.</summary>
    /// <param name="database">The database.</param>
    /// <param name="name">The property.</param>
    /// <returns>The value.</returns>
    /// <exception cref="InvalidDataException">The property is missing.</exception>
    [SupportedOSPlatform("windows")]
    private static string ReadProperty(UiInstallerDatabase database, string name) =>
        database.Read($"SELECT `Value` FROM `Property` WHERE `Property`='{name}'", 1) is [[var value]] ? value : throw new InvalidDataException($"The installer has no property {name}.");

    /// <summary>Reads the version in the list of installed applications.</summary>
    /// <param name="database">The database.</param>
    /// <returns>The version.</returns>
    /// <exception cref="InvalidDataException">The entry is missing.</exception>
    [SupportedOSPlatform("windows")]
    private static string ReadDisplayVersion(UiInstallerDatabase database) =>
        database.Read($"SELECT `Value` FROM `Registry` WHERE `Key`='{UiInstaller.EntryKey}' AND `Name`='{nameof(DisplayVersion)}'", 1) is [[var value]]
            ? value
            : throw new InvalidDataException("The installer has no entry for the list of installed applications.");
}
