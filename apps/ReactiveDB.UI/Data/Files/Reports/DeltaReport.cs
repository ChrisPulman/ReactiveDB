// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Files.Lake;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Files.Reports;

/// <summary>Describes a Delta Lake table from its log.</summary>
internal static class DeltaReport
{
    /// <summary>Reads the log.</summary>
    /// <param name="origin">Table and version.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Overview, versions, files, partitions, schema and settings.</returns>
    internal static async Task<FileReport> ReadAsync(FileOrigin origin, CancellationToken cancellationToken)
    {
        var log = await DeltaLog.ReadAsync(origin.Path, origin.Point.Id, cancellationToken).ConfigureAwait(false);
        var partitions = new PartitionSizes();
        var (files, size, count) = Files(log, partitions);
        List<(string Name, object? Value)> facts =
        [
            ("Format", "Delta Lake"),
            ("Name", log.Name),
            ("Folder", origin.Path),
            ("Version shown", CellText.Format(origin.Point.Id ?? log.Versions[^1].Number)),
            ("Newest version", CellText.Format(log.Versions[^1].Number)),
            ("Rows", count),
            ("Number of files", (long)log.Files.Count),
            ("Size", StatusText.Size(size)),
            ("Partitioned by", string.Join(", ", log.PartitionColumns)),
            ("Protocol", log.Protocol),
        ];
        return new(facts, [Versions(log), files, .. partitions.Lists(), SchemaField.List(log.Schema), FileReports.Settings("Settings", log.Settings)]);
    }

    /// <summary>Lists the versions, the newest first.</summary>
    /// <param name="log">History.</param>
    /// <returns>The list, whose rows can be opened.</returns>
    private static FileList Versions(DeltaLog log)
    {
        var count = Math.Min(log.Versions.Count, FileList.MaximumRows);
        var (rows, points) = (new object?[count][], new LakePoint[count]);
        for (var index = 0; index < count; index++)
        {
            var version = log.Versions[^(index + 1)];
            rows[index] = [version.Number, version.Time?.LocalDateTime, version.Operation, (long)version.Added, (long)version.Removed, version.Details];
            points[index] = new(version.Number);
        }

        return new("Versions", ["Version", "Time", "Operation", "Files added", "Files removed", "Details"], rows) { Points = points, Note = FileList.Limit(log.Versions.Count, "version") };
    }

    /// <summary>Lists the files of the version, and adds them up.</summary>
    /// <param name="log">History.</param>
    /// <param name="partitions">Counts the files of each partition.</param>
    /// <returns>Files, size and the number of rows when every file tells it.</returns>
    private static (FileList Files, long Bytes, long? Rows) Files(DeltaLog log, PartitionSizes partitions)
    {
        var rows = new List<object?[]>();
        var bytes = 0L;
        long? count = 0;
        foreach (var file in log.Files)
        {
            bytes += file.Bytes ?? 0;
            count += file.Rows;
            partitions.Add(file.Partition, file.Bytes ?? 0);
            if (rows.Count < FileList.MaximumRows)
            {
                rows.Add([file.Path, file.Partition, file.Rows, file.Bytes, file.Modified?.LocalDateTime, file.Version]);
            }
        }

        var list = new FileList("Files", ["File", "Partition", "Rows", "Bytes", "Changed", "Added in version"], [.. rows]) { Note = FileList.Limit(log.Files.Count, "file") };
        return (list, bytes, count);
    }
}
