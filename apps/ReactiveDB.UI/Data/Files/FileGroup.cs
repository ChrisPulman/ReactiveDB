// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.UI.Data.Files;

/// <summary>Combines files of one format into one table.</summary>
internal static class FileGroup
{
    /// <summary>Most files read as one table.</summary>
    internal const int MaximumFiles = 100_000;

    /// <summary>Directory name of a missing partition value.</summary>
    private const string MissingPartition = "__HIVE_DEFAULT_PARTITION__";

    /// <summary>Finds the data files that a pattern matches. Links, hidden files and files of lake tables are left out, as in the explorer.</summary>
    /// <param name="pattern">Pattern relative to the directory, such as <c>**/*.csv</c>.</param>
    /// <param name="folder">Directory.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>Full paths in name order, and whether queries must name the files one by one.</returns>
    /// <exception cref="NotSupportedException">Too many files match.</exception>
    internal static (List<string> Files, bool IsListed) Find(string pattern, string folder, CancellationToken cancellationToken)
    {
        var scan = new FileScan(folder, MaximumFiles, new(pattern));
        scan.Run(cancellationToken);
        if (scan.IsPartial)
        {
            throw new NotSupportedException($"More than {MaximumFiles:N0} files match {pattern}. Choose a pattern for fewer files.");
        }

        scan.Files.Sort(StringComparer.Ordinal);

        // Only the application treats a bracket that is not closed as an ordinary character.
        return (scan.Files, !scan.IsSearchable || scan.Tables.Count != 0 || pattern.Contains('['));
    }

    /// <summary>Creates the table.</summary>
    /// <param name="name">Name shown in the explorer.</param>
    /// <param name="files">Full paths, at least one.</param>
    /// <param name="options">How the files are combined.</param>
    /// <param name="cancellationToken">Stops reading the first file.</param>
    /// <returns>The table.</returns>
    /// <exception cref="NotSupportedException">The files cannot be combined.</exception>
    internal static async Task<FileRelation> CreateAsync(string name, List<string> files, GroupOptions options, CancellationToken cancellationToken)
    {
        var first = files[0];
        var kind = FileFormats.Kind(first)!.Value;
        if (kind is FileKind.Excel)
        {
            throw new NotSupportedException("Workbooks cannot be read as one table. Import them into a database instead.");
        }

        if (files.Find(file => FileFormats.Kind(file) != kind) is { } other)
        {
            throw new NotSupportedException($"{Path.GetFileName(first)} and {Path.GetFileName(other)} have different formats. Choose files of one format.");
        }

        var detail = $"{FileFormats.Name(first)} · {(files.Count == 1 ? "1 file" : $"{files.Count:N0} files as one table")}";
        var origin = new FileOrigin(kind, first) { Files = files, Group = options };
        var function = FileFormats.Function(first);
        if (function.Length == 0)
        {
            return FileRelation.Decoded(SqlName.Simple(name, "files"), detail, origin);
        }

        if (files.Find(static file => !FileCompression.IsReadInPlace(file)) is { } compressed)
        {
            throw new NotSupportedException($"{Path.GetFileName(compressed)} is compressed in a way that only works for single files. Decompress it, or use .gz or .zst.");
        }

        var argument = options.Pattern.Length != 0 && !options.IsListed ? SqlName.Literal(options.Pattern) : Paths(files, options.Folder);
        if (kind is not FileKind.Text)
        {
            return new(name, detail, $"{function}({argument}{options.Arguments()})", null) { Origin = origin };
        }

        var detected = (await TextSniffer.DetectAsync(first, cancellationToken).ConfigureAwait(false)).Options;
        return detected.Encoding is TextEncoding.Utf8
            ? FileRelation.FromText(name, detail, new(argument, first, options.Arguments(), detected, detected), origin)
            : throw new NotSupportedException($"{Path.GetFileName(first)} is not UTF-8 text. Files that are read as one table must be UTF-8 text.");
    }

    /// <summary>Adds the columns that come from the path of a file.</summary>
    /// <param name="rows">Rows of the file.</param>
    /// <param name="path">Full path.</param>
    /// <param name="options">Which columns are wanted.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Rows with further columns.</returns>
    internal static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> WithPathAsync(
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows,
        string path,
        GroupOptions options,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var values = options.HasPartitions ? Partitions(Path.GetRelativePath(options.Folder, path)) : [];
        if (options.HasFileColumn)
        {
            values.Add((GroupOptions.FileColumn, Path.GetFileName(path)));
        }

        await foreach (var row in rows.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            if (values.Count == 0)
            {
                yield return row;
                continue;
            }

            var complete = new Dictionary<string, object?>(row, StringComparer.OrdinalIgnoreCase);
            foreach (var (name, value) in values)
            {
                _ = complete.TryAdd(name, value);
            }

            yield return complete;
        }
    }

    /// <summary>Reads the partition values from the directories of a path.</summary>
    /// <param name="path">Path relative to the opened directory.</param>
    /// <returns>Names and values in directory order.</returns>
    internal static List<(string Name, string? Value)> Partitions(string path)
    {
        var values = new List<(string Name, string? Value)>();
        foreach (var directory in (Path.GetDirectoryName(path) ?? string.Empty).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
        {
            var separator = directory.IndexOf('=', StringComparison.Ordinal);
            if (separator <= 0)
            {
                continue;
            }

            var value = Uri.UnescapeDataString(directory[(separator + 1)..]);
            values.Add((Uri.UnescapeDataString(directory[..separator]), value == MissingPartition ? null : value));
        }

        return values;
    }

    /// <summary>Writes paths as a SQL list.</summary>
    /// <param name="files">Full paths.</param>
    /// <param name="folder">Opened directory.</param>
    /// <returns>The list with paths relative to the directory.</returns>
    private static string Paths(List<string> files, string folder) =>
        $"[{string.Join(", ", files.ConvertAll(file => FilePattern.Literal(Path.GetRelativePath(folder, file).Replace(Path.DirectorySeparatorChar, '/'))))}]";
}
