// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Formats.Tar;
using System.IO.Compression;
using System.Text;

namespace ReactiveDB.Verification;

/// <summary>Writes and reads the application archives. They contain only regular files below one folder.</summary>
internal static class UiArchive
{
    /// <summary>Permissions of files that the system does not run.</summary>
    private const UnixFileMode DataMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;

    /// <summary>The permissions that let everybody run a file.</summary>
    private const UnixFileMode Execute = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;

    /// <summary>Reads the files that <c>PackageUi.cs</c> laid out.</summary>
    /// <param name="folder">The application folder, which becomes the only folder at the root of the archive.</param>
    /// <param name="runtime">The runtime identifier.</param>
    /// <returns>The files in the order of their names.</returns>
    /// <exception cref="InvalidDataException">The folder contains a link or is not a complete application.</exception>
    internal static List<UiFile> ReadFolder(string folder, string runtime)
    {
        var root = new DirectoryInfo(folder);
        var files = new List<UiFile>();
        foreach (var item in root.EnumerateFileSystemInfos("*", SearchOption.AllDirectories))
        {
            if (item.LinkTarget is not null)
            {
                throw new InvalidDataException($"'{item.FullName}' is a link.");
            }

            if (item is not FileInfo file)
            {
                continue;
            }

            var name = $"{root.Name}/{Path.GetRelativePath(root.FullName, file.FullName).Replace(Path.DirectorySeparatorChar, '/')}";
            var mode = OperatingSystem.IsWindows() ? DataMode : File.GetUnixFileMode(file.FullName) | DataMode;
            files.Add(new(name, name == UiRelease.GetExecutable(runtime) ? mode | Execute : mode, file.LastWriteTimeUtc, File.ReadAllBytes(file.FullName)));
        }

        files.Sort(static (left, right) => string.CompareOrdinal(left.Name, right.Name));
        Validate(files, runtime);
        return files;
    }

    /// <summary>Writes a new archive.</summary>
    /// <param name="path">The archive, which must not exist.</param>
    /// <param name="files">The files.</param>
    /// <param name="runtime">The runtime identifier, which decides about the format.</param>
    internal static void Write(string path, List<UiFile> files, string runtime)
    {
        Validate(files, runtime);
        using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        if (UiRelease.IsWindows(runtime))
        {
            using var archive = new ZipArchive(output, ZipArchiveMode.Create);
            foreach (var file in files)
            {
                var entry = archive.CreateEntry(file.Name, CompressionLevel.SmallestSize);
                entry.LastWriteTime = file.Modified;
                using var target = entry.Open();
                target.Write(file.Content);
            }

            return;
        }

        using var compressed = new GZipStream(output, CompressionLevel.SmallestSize);
        using var writer = new TarWriter(compressed, TarEntryFormat.Pax);
        foreach (var file in files)
        {
            using var content = new MemoryStream(file.Content, writable: false);
            writer.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, file.Name) { Mode = file.Mode, ModificationTime = file.Modified, DataStream = content });
        }
    }

    /// <summary>Reads and validates an archive without writing its files to disk.</summary>
    /// <param name="path">The archive.</param>
    /// <param name="runtime">The runtime identifier.</param>
    /// <returns>The files in the order of the archive.</returns>
    /// <exception cref="InvalidDataException">The archive has unsafe or unexpected entries, or is not a complete application.</exception>
    internal static List<UiFile> Read(string path, string runtime)
    {
        using var input = File.OpenRead(path);
        var files = UiRelease.IsWindows(runtime) ? ReadZip(input) : ReadTar(input);
        Validate(files, runtime);
        return files;
    }

    /// <summary>Requires the project licence and the notices in the application data folder.</summary>
    /// <param name="files">The files with archive paths.</param>
    /// <param name="runtime">The runtime identifier.</param>
    /// <exception cref="InvalidDataException">A licence or a required component notice is missing.</exception>
    internal static void RequireNotices(List<UiFile> files, string runtime)
    {
        var folder = UiRelease.GetFolder(runtime) + (runtime.StartsWith("osx-", StringComparison.Ordinal) ? "/Contents/Resources/" : "/");
        foreach (var name in (string[])["LICENSE", "THIRD-PARTY-NOTICES.txt"])
        {
            var file = files.Find(file => file.Name == folder + name);
            if (file is null || string.IsNullOrWhiteSpace(Encoding.UTF8.GetString(file.Content)))
            {
                throw new InvalidDataException($"'{folder}{name}' is missing or empty.");
            }
        }

        var notices = Encoding.UTF8.GetString(files.Find(file => file.Name == $"{folder}THIRD-PARTY-NOTICES.txt")!.Content);
        string[] required =
        [
            "Avalonia.Fonts.Inter", "SIL OPEN FONT LICENSE", "SkiaSharp.NativeAssets", "HarfBuzzSharp.NativeAssets",
            "Microsoft.NETCore.App.Runtime.NativeAOT", "SQLite ", "Npgsql", "MySqlConnector", "Microsoft.Data.SqlClient ",
        ];
        if (UiRelease.IsWindows(runtime))
        {
            required = [.. required, "Avalonia.Angle.Windows.Natives", "Microsoft.Data.SqlClient.SNI.runtime"];
        }

        foreach (var component in required)
        {
            if (!notices.Contains(component, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"The notices for {runtime} do not name '{component}'.");
            }
        }
    }

    /// <summary>Reads a ZIP archive.</summary>
    /// <param name="input">The archive.</param>
    /// <returns>The files.</returns>
    private static List<UiFile> ReadZip(Stream input)
    {
        using var archive = new ZipArchive(input, ZipArchiveMode.Read);
        var files = new List<UiFile>(archive.Entries.Count);
        foreach (var entry in archive.Entries)
        {
            using var source = entry.Open();
            using var content = new MemoryStream();
            source.CopyTo(content);
            files.Add(new(entry.FullName, DataMode, entry.LastWriteTime, content.ToArray()));
        }

        return files;
    }

    /// <summary>Reads a compressed TAR archive.</summary>
    /// <param name="input">The archive.</param>
    /// <returns>The files.</returns>
    /// <exception cref="InvalidDataException">An entry is not a regular file.</exception>
    private static List<UiFile> ReadTar(Stream input)
    {
        using var expanded = new GZipStream(input, CompressionMode.Decompress);
        using var reader = new TarReader(expanded);
        var files = new List<UiFile>();
        while (reader.GetNextEntry() is { } entry)
        {
            if (entry.EntryType is not TarEntryType.RegularFile)
            {
                throw new InvalidDataException($"'{entry.Name}' is not a regular file.");
            }

            using var content = new MemoryStream();
            entry.DataStream?.CopyTo(content);
            files.Add(new(entry.Name, entry.Mode, entry.ModificationTime, content.ToArray()));
        }

        return files;
    }

    /// <summary>Checks names, permissions and the presence of the program.</summary>
    /// <param name="files">The files.</param>
    /// <param name="runtime">The runtime identifier.</param>
    /// <exception cref="InvalidDataException">A file is not allowed or the program is missing.</exception>
    private static void Validate(List<UiFile> files, string runtime)
    {
        var folder = $"{UiRelease.GetFolder(runtime)}/";
        var executable = UiRelease.GetExecutable(runtime);
        var hasProgram = false;

        // Windows and macOS do not distinguish the case of names.
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in files)
        {
            if (!file.Name.StartsWith(folder, StringComparison.Ordinal) || !IsSafe(file.Name) || !names.Add(file.Name))
            {
                throw new InvalidDataException($"Unsafe, duplicate or misplaced archive entry '{file.Name}'.");
            }

            if (IsSymbol(file.Name))
            {
                throw new InvalidDataException($"Debug symbols are not released: '{file.Name}'.");
            }

            if (file.Name != executable)
            {
                continue;
            }

            hasProgram = file.Content.Length != 0 && (UiRelease.IsWindows(runtime) || (file.Mode & Execute) == Execute);
        }

        if (!hasProgram)
        {
            throw new InvalidDataException($"'{executable}' is missing, empty or not executable.");
        }

        RequireNotices(files, runtime);
    }

    /// <summary>Determines whether every system extracts a name below the target folder.</summary>
    /// <param name="name">The entry name.</param>
    /// <returns>Whether the name is safe.</returns>
    private static bool IsSafe(string name)
    {
        if (name.AsSpan().ContainsAny("\\:\0"))
        {
            return false;
        }

        foreach (var part in name.AsSpan().Split('/'))
        {
            if (name.AsSpan(part) is "" or "." or "..")
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Recognizes debug symbols of all systems.</summary>
    /// <param name="name">The entry name.</param>
    /// <returns>Whether the file belongs to the separate symbols.</returns>
    private static bool IsSymbol(string name) =>
        name.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase)
        || name.EndsWith(".dbg", StringComparison.OrdinalIgnoreCase)
        || name.Contains(".dSYM/", StringComparison.OrdinalIgnoreCase);
}
