// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data.Native;

namespace ReactiveDB.UI.Data.Admin;

/// <summary>Names and finds backup files. Nothing here deletes a file on its own.</summary>
internal static class BackupFiles
{
    /// <summary>Text between the name of a database and the time of its backup.</summary>
    private const string Mark = "-backup";

    /// <summary>Extensions of compressed backups.</summary>
    private static readonly string[] Compressed = [NativeMaintenance.GzipExtension, NativeMaintenance.ZstandardExtension];

    /// <summary>Gets the folder for new files that belong to no other file. Not every system has a folder for documents.</summary>
    internal static string DefaultFolder =>
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) is { Length: > 0 } documents ? documents : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>Gets how the operating system compares file names.</summary>
    private static StringComparison NameComparison => OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    /// <summary>Completes what the user typed as the path of a new file.</summary>
    /// <param name="text">Path or name.</param>
    /// <param name="extension">Extension for a name that has none.</param>
    /// <returns>The complete path. A name without a folder belongs to <see cref="DefaultFolder"/>.</returns>
    internal static string FullPath(string text, string extension) =>
        text.Length == 0 ? text : Path.GetFullPath(Path.HasExtension(text) ? text : $"{text}{extension}", DefaultFolder);

    /// <summary>Suggests a file for a database that has none.</summary>
    /// <param name="name">Name of the database.</param>
    /// <returns>A free path.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string SuggestNew(string name) =>
        FreeName(Path.Combine(DefaultFolder, $"{string.Concat(name.Split(Path.GetInvalidFileNameChars()))}{SourceFactory.DatabaseExtension}"));

    /// <summary>Suggests a name that sorts by time.</summary>
    /// <param name="database">Path or name of the database.</param>
    /// <param name="time">Local time of the backup.</param>
    /// <returns>A file name without an extension.</returns>
    internal static string Suggest(string database, DateTimeOffset time) =>
        $"{Path.GetFileNameWithoutExtension(database)}{Mark}-{time.ToString("yyyy-MM-dd-HHmmss", CultureInfo.InvariantCulture)}";

    /// <summary>Finds a name that no file uses, by adding a number when it has to.</summary>
    /// <param name="path">Preferred path.</param>
    /// <returns>The path, or one with a number behind its name.</returns>
    internal static string FreeName(string path)
    {
        var start = Path.Combine(Path.GetDirectoryName(path) ?? string.Empty, Path.GetFileNameWithoutExtension(path));
        var free = path;
        for (var number = 1 + 1; IsUsed(free); number++)
        {
            free = $"{start}-{number.ToString(CultureInfo.InvariantCulture)}{Path.GetExtension(path)}";
        }

        return free;
    }

    /// <summary>Suggests a file for a restored backup. Its name shows that it is a database of its own and not one of the backups.</summary>
    /// <param name="backup">Path of the backup.</param>
    /// <returns>A free path beside the backup.</returns>
    internal static string SuggestRestored(string backup)
    {
        var name = Path.GetFileName(IsCompressed(backup) ? Path.GetFileNameWithoutExtension(backup) : backup);
        var (start, extension) = (Path.GetFileNameWithoutExtension(name), Path.GetExtension(name));
        var end = start.LastIndexOf(Mark, NameComparison);
        return FreeName(Path.Combine(Path.GetDirectoryName(backup) ?? string.Empty, $"{(end > 0 ? start[..end] : start)}-restored{extension}"));
    }

    /// <summary>Reports whether a database or its change log uses a path.</summary>
    /// <param name="path">Path.</param>
    /// <returns>Whether a new database cannot have it.</returns>
    internal static bool IsUsed(string path) => File.Exists(path) || Directory.Exists(DatabaseFiles.Log(path));

    /// <summary>Names the file that is written before it gets its final name. No other file has this name.</summary>
    /// <param name="path">Final path.</param>
    /// <returns>A path in the same folder.</returns>
    internal static string PartialOf(string path) => $"{path}.{Guid.NewGuid():N}.partial";

    /// <summary>Finds the backups of a database.</summary>
    /// <param name="database">Path of the database.</param>
    /// <param name="folders">Folders to search, some of which can be missing or equal.</param>
    /// <returns>Backups, newest first.</returns>
    internal static AdminTable Find(string database, params string?[] folders)
    {
        var start = $"{Path.GetFileNameWithoutExtension(database)}{Mark}";
        var extension = Path.GetExtension(database);
        var found = new List<FileInfo>();
        var searched = new HashSet<string>();
        foreach (var folder in folders)
        {
            if (!Directory.Exists(folder) || !searched.Add(Path.GetFullPath(folder)))
            {
                continue;
            }

            foreach (var file in new DirectoryInfo(folder).EnumerateFiles())
            {
                if (file.Name.StartsWith(start, NameComparison) && IsBackup(file.Name, extension))
                {
                    found.Add(file);
                }
            }
        }

        found.Sort(static (left, right) => right.LastWriteTimeUtc.CompareTo(left.LastWriteTimeUtc));
        return new(
            [new(AdminNames.Name), new(AdminNames.Saved, AdminFormat.Time), new(AdminNames.Size, AdminFormat.Size), new(AdminNames.Path)],
            [.. found.ConvertAll(static file => new object?[] { file.Name, file.LastWriteTimeUtc, file.Length, file.FullName })]);
    }

    /// <summary>Reports whether a file is compressed.</summary>
    /// <param name="path">File name.</param>
    /// <returns>Whether it must be unpacked before it can be opened.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool IsCompressed(string path) => Array.Exists(Compressed, extension => path.EndsWith(extension, StringComparison.OrdinalIgnoreCase));

    /// <summary>Reports whether a file name has the extension of a backup. Only copies of a ReactiveDB database can be compressed.</summary>
    /// <param name="name">File name.</param>
    /// <param name="extension">Extension of the database.</param>
    /// <returns>Whether it does.</returns>
    private static bool IsBackup(string name, string extension)
    {
        if (extension.Equals(SourceFactory.DatabaseExtension, StringComparison.OrdinalIgnoreCase) && IsCompressed(name))
        {
            name = Path.GetFileNameWithoutExtension(name);
        }

        return name.EndsWith(extension, StringComparison.OrdinalIgnoreCase);
    }
}
