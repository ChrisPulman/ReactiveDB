// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Files.Reports;

/// <summary>Describes files that are read as one table.</summary>
internal static class GroupReport
{
    /// <summary>Lists the files without opening them.</summary>
    /// <param name="relation">Relation.</param>
    /// <param name="folder">Opened directory.</param>
    /// <returns>Overview, files, partitions and options.</returns>
    internal static FileReport Read(FileRelation relation, string folder)
    {
        var origin = relation.Origin;
        var group = origin.Group ?? new GroupOptions();
        var partitions = new PartitionSizes();
        var (files, total) = Files(origin.Files, folder, partitions);
        List<(string Name, object? Value)> facts =
        [
            ("Format", FileFormats.Name(origin.Path)),
            ("Number of files", (long)origin.Files.Count),
            ("Size", StatusText.Size(total)),
            ("Pattern", group.Pattern),
            ("Folder", folder),
            ("Columns are matched", "By name"),
            ("Partition folders become columns", group.HasPartitions ? "Yes" : "No"),
            ("Column with the file name", group.HasFileColumn ? "Yes" : "No"),
        ];
        List<FileList> lists = [files, .. partitions.Lists()];
        if (relation.Text is { } text)
        {
            lists.Add(TextNames.List(text.Options, text.Detected));
        }

        return new(facts, lists);
    }

    /// <summary>Lists the files.</summary>
    /// <param name="paths">Full paths.</param>
    /// <param name="folder">Opened directory.</param>
    /// <param name="partitions">Counts the files of each partition.</param>
    /// <returns>The list and the size of all files.</returns>
    private static (FileList List, long Bytes) Files(IReadOnlyList<string> paths, string folder, PartitionSizes partitions)
    {
        var rows = new object?[Math.Min(paths.Count, FileList.MaximumRows)][];
        var total = 0L;
        for (var index = 0; index < paths.Count; index++)
        {
            var file = new FileInfo(paths[index]);
            var relative = Path.GetRelativePath(folder, paths[index]);
            var size = file.Exists ? file.Length : 0;
            total += size;
            partitions.Add(string.Join('/', FileGroup.Partitions(relative).ConvertAll(static value => $"{value.Name}={value.Value ?? "NULL"}")), size);
            if (index < rows.Length)
            {
                rows[index] = file.Exists ? [relative, size, file.LastWriteTime] : [relative, null, null];
            }
        }

        return (new("Files", ["File", "Bytes", "Changed"], rows) { Note = FileList.Limit(paths.Count, "file") }, total);
    }
}
