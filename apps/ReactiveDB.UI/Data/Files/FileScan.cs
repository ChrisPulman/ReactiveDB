// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Enumeration;
using System.Runtime.CompilerServices;

namespace ReactiveDB.UI.Data.Files;

/// <summary>Finds data files and lakehouse tables below a directory without following links.</summary>
/// <param name="root">Full path of the opened directory.</param>
/// <param name="maximum">Most files kept.</param>
/// <param name="pattern">Pattern that the files must match, or null for all of them.</param>
internal sealed class FileScan(string root, int maximum = FileScan.MaximumFiles, FilePattern? pattern = null)
{
    /// <summary>Most files kept, which bounds the size of the explorer.</summary>
    internal const int MaximumFiles = 5000;

    /// <summary>Deepest visited directory.</summary>
    private const int MaximumDepth = 32;

    /// <summary>Entries up to which queries can search for files themselves. A query visits every entry twice for <c>**</c>, and stops after 100,000 visits.</summary>
    private const int SearchableEntries = 40_000;

    /// <summary>Entries that are left out.</summary>
    private const FileAttributes Unlisted = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint;

    /// <summary>All entries are visited, because the ones that are left out matter for queries with patterns.</summary>
    private static readonly EnumerationOptions Entries = new() { AttributesToSkip = FileAttributes.None, IgnoreInaccessible = false };

    /// <summary>Number of visited entries.</summary>
    private int _visited;

    /// <summary>Whether there is an entry that a query with a pattern would refuse, or read although it is not listed.</summary>
    private bool _hasObstacle;

    /// <summary>Gets the full paths of data files, each directory before the ones inside it.</summary>
    internal List<string> Files { get; } = [];

    /// <summary>Gets the full paths of lakehouse table directories.</summary>
    internal List<string> Tables { get; } = [];

    /// <summary>Gets a value indicating whether there are more files than were kept.</summary>
    internal bool IsPartial { get; private set; }

    /// <summary>Gets a value indicating whether a query with a pattern finds the same files. Otherwise it must name them one by one.</summary>
    internal bool IsSearchable => !IsPartial && !_hasObstacle && _visited <= SearchableEntries && !FilePattern.HasReserved(root);

    /// <summary>Visits every directory.</summary>
    /// <param name="cancellationToken">Stops the search.</param>
    internal void Run(CancellationToken cancellationToken)
    {
        var pending = new Stack<(string Path, int Depth)>();
        pending.Push((root, 0));
        while (!IsPartial && pending.TryPop(out var directory))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (FileFormats.IsTable(directory.Path))
            {
                Tables.Add(directory.Path);
                continue;
            }

            var (files, children) = Read(directory.Path, cancellationToken);
            AddFiles(files);
            children.Sort(StringComparer.OrdinalIgnoreCase);
            for (var index = directory.Depth == MaximumDepth ? -1 : children.Count - 1; index >= 0; index--)
            {
                pending.Push((children[index], directory.Depth + 1));
            }
        }
    }

    /// <summary>Writes a path relative to the opened directory the way queries name it.</summary>
    /// <param name="path">Full path.</param>
    /// <returns>The relative path with forward slashes.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string Relative(string path) => Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/');

    /// <summary>Groups files of one format below the opened directory and below each directory in it, so that a group can be read as one table.</summary>
    /// <returns>Patterns with their files, only where at least two files match, and whether queries must name the files one by one.</returns>
    internal IEnumerable<(string Pattern, List<string> Files, bool IsListed)> Groups()
    {
        var groups = new OrderedDictionary<(string Directory, string Extension), List<string>>();
        foreach (var file in Files)
        {
            var extension = FileFormats.GroupExtension(file);
            if (extension is null)
            {
                continue;
            }

            var relative = Relative(file);
            var separator = relative.IndexOf('/', StringComparison.Ordinal);
            Add((string.Empty, extension), file);
            if (separator >= 0)
            {
                Add((relative[..(separator + 1)], extension), file);
            }
        }

        foreach (var ((directory, extension), files) in groups)
        {
            if (files.Count < 2)
            {
                continue;
            }

            var isFlat = IsFlat(directory, files);
            var isListed = !IsSearchable || FilePattern.HasReserved(directory) || (!isFlat && Tables.Exists(table => Relative(table).StartsWith(directory, StringComparison.Ordinal)));
            yield return ($"{directory}{(isFlat ? string.Empty : "**/")}*{extension}", files, isListed);
        }

        void Add((string Directory, string Extension) key, string file)
        {
            if (!groups.TryGetValue(key, out var files))
            {
                files = [];
                groups.Add(key, files);
            }

            files.Add(file);
        }
    }

    /// <summary>Gets attributes that hide a name with a leading dot on every system, although Windows shows it.</summary>
    /// <param name="entry">File or directory.</param>
    /// <returns>The attributes.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static FileAttributes Attributes(ref FileSystemEntry entry) => entry.FileName.StartsWith('.') ? entry.Attributes | FileAttributes.Hidden : entry.Attributes;

    /// <summary>Reports whether every file of a group lies directly in its directory.</summary>
    /// <param name="directory">Relative directory with a trailing slash, or empty text.</param>
    /// <param name="files">Full paths.</param>
    /// <returns>Whether no file is in a deeper directory.</returns>
    private bool IsFlat(string directory, List<string> files)
    {
        foreach (var file in files)
        {
            if (Relative(file).AsSpan(directory.Length).Contains('/'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Reads one directory.</summary>
    /// <param name="directory">Full path.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>Full paths of the listed files and directories in it.</returns>
    private (List<string> Files, List<string> Directories) Read(string directory, CancellationToken cancellationToken)
    {
        List<string> files = [];
        List<string> directories = [];
        try
        {
            var entries = new FileSystemEnumerable<(string Path, FileAttributes Attributes)>(directory, static (ref entry) => (entry.ToFullPath(), Attributes(ref entry)), Entries);
            foreach (var (path, attributes) in entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _visited++;
                var isDirectory = (attributes & FileAttributes.Directory) != 0;
                if ((attributes & Unlisted) == 0)
                {
                    (isDirectory ? directories : files).Add(path);
                }
                else
                {
                    _hasObstacle |= isDirectory || (attributes & FileAttributes.ReparsePoint) != 0 || FileFormats.IsSupported(path);
                }
            }
        }
        catch (Exception error) when (error is UnauthorizedAccessException or DirectoryNotFoundException && directory != root)
        {
            // A directory that cannot be read does not hide the others.
            _hasObstacle = true;
        }

        return (files, directories);
    }

    /// <summary>Adds the data files of a directory.</summary>
    /// <param name="files">Full paths of all files in it.</param>
    private void AddFiles(List<string> files)
    {
        files.Sort(StringComparer.OrdinalIgnoreCase);
        foreach (var file in files)
        {
            if (!FileFormats.IsSupported(file) || pattern?.IsMatch(Relative(file)) == false)
            {
                continue;
            }

            if (Files.Count == maximum)
            {
                IsPartial = true;
                return;
            }

            Files.Add(file);
        }
    }
}
