// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data.Files.Lake;

namespace ReactiveDB.UI.Data.Files.Reports;

/// <summary>Describes an Iceberg table from its metadata.</summary>
internal static class IcebergReport
{
    /// <summary>Title of the column with the snapshot.</summary>
    private const string Snapshot = "Snapshot";

    /// <summary>Title of the list with the files.</summary>
    private const string Files = "Files";

    /// <summary>Reads the metadata.</summary>
    /// <param name="origin">Table and snapshot.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Overview, snapshots, branches and tags, files, schema and settings.</returns>
    internal static async Task<FileReport> ReadAsync(FileOrigin origin, CancellationToken cancellationToken)
    {
        var metadata = await IcebergMetadata.ReadAsync(origin.Path, cancellationToken).ConfigureAwait(false);
        var shown = metadata.Resolve(origin.Point);
        var snapshot = metadata.Snapshots.Find(item => item.Id == shown);
        List<(string Name, object? Value)> facts =
        [
            ("Format", "Apache Iceberg"),
            ("Format version", metadata.FormatVersion),
            ("Folder", TableFiles.IcebergRoot(origin.Path)),
            ("Metadata", Path.GetFileName(origin.Path)),
            ("Written to", metadata.Location),
            ("Changed", metadata.Updated?.LocalDateTime),
            ("Snapshot shown", CellText.Format(shown)),
            ("Current snapshot", metadata.Current),
            ("Rows", snapshot?.Rows),
            ("Number of files", snapshot?.Files),
            ("Partitioned by", metadata.Partitioning),
        ];
        var files = FileList.Later(Files, (_, token) => FilesAsync(origin.Path, metadata.Location, snapshot, token));
        return new(facts, [Snapshots(metadata), References(metadata), files, SchemaField.List(metadata.Schema), History(metadata), FileReports.Settings("Settings", metadata.Settings)]);
    }

    /// <summary>Lists the snapshots, the newest first.</summary>
    /// <param name="metadata">Table.</param>
    /// <returns>The list, whose rows can be opened.</returns>
    private static FileList Snapshots(IcebergMetadata metadata)
    {
        var count = metadata.Snapshots.Count;
        var (rows, points) = (new object?[count][], new LakePoint[count]);
        for (var index = 0; index < count; index++)
        {
            var snapshot = metadata.Snapshots[^(index + 1)];
            var names = metadata.References.FindAll(reference => reference.Snapshot == snapshot.Id).ConvertAll(static reference => reference.Name);
            rows[index] =
            [
                Id(snapshot.Id),
                snapshot.Time?.LocalDateTime,
                snapshot.Operation,
                string.Join(", ", names),
                snapshot.Rows,
                snapshot.Added,
                snapshot.Deleted,
                snapshot.Files,
                snapshot.Parent is { } parent ? Id(parent) : null,
            ];
            points[index] = new(snapshot.Id);
        }

        return new("Snapshots", [Snapshot, "Time", "Operation", "Branches and tags", "Rows", "Rows added", "Rows deleted", Files, "Follows"], rows) { Points = points };
    }

    /// <summary>Lists branches and tags.</summary>
    /// <param name="metadata">Table.</param>
    /// <returns>The list, whose rows can be opened.</returns>
    private static FileList References(IcebergMetadata metadata)
    {
        var count = metadata.References.Count;
        var (rows, points) = (new object?[count][], new LakePoint[count]);
        for (var index = 0; index < count; index++)
        {
            var reference = metadata.References[index];
            var snapshot = metadata.Snapshots.Find(item => item.Id == reference.Snapshot);
            rows[index] = [reference.Name, reference.IsBranch ? "Branch" : "Tag", Id(reference.Snapshot), snapshot?.Time?.LocalDateTime, snapshot?.Rows];
            points[index] = new(null, reference.Name);
        }

        return new("Branches and tags", ["Name", "Kind", Snapshot, "Time", "Rows"], rows) { Points = points };
    }

    /// <summary>Lists when each snapshot became the current one.</summary>
    /// <param name="metadata">Table.</param>
    /// <returns>The list.</returns>
    private static FileList History(IcebergMetadata metadata)
    {
        var count = metadata.History.Count;
        var rows = new object?[count][];
        for (var index = 0; index < count; index++)
        {
            var (time, snapshot) = metadata.History[^(index + 1)];
            rows[index] = [time.LocalDateTime, Id(snapshot), metadata.Snapshots.Exists(item => item.Id == snapshot) ? "Yes" : "No, it was removed"];
        }

        return new("History", ["Current since", Snapshot, "Still exists"], rows);
    }

    /// <summary>Lists the files of a snapshot.</summary>
    /// <param name="path">Metadata file.</param>
    /// <param name="location">Location in which the writer stored the table.</param>
    /// <param name="snapshot">Snapshot, or null for an empty table.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The list.</returns>
    private static async Task<FileList> FilesAsync(string path, string location, IcebergVersion? snapshot, CancellationToken cancellationToken)
    {
        var rows = new List<object?[]>();
        var count = 0L;
        if (snapshot is not null)
        {
            await foreach (var file in IcebergManifests.ReadAsync(snapshot.ManifestList, TableFiles.Iceberg(path, location), cancellationToken).ConfigureAwait(false))
            {
                count++;
                if (rows.Count < FileList.MaximumRows)
                {
                    rows.Add([Relative(file.Path, location), Contents(file.Content), file.Format, file.Partition, file.Rows, file.Bytes, file.Snapshot is { } id ? Id(id) : null]);
                }
            }
        }

        return new(Files, ["File", "Contents", "Format", "Partition", "Rows", "Bytes", "Added in snapshot"], [.. rows]) { Note = FileList.Limit(count, "file") };
    }

    /// <summary>Names the contents of a file.</summary>
    /// <param name="content">Kind of contents.</param>
    /// <returns>The name.</returns>
    private static string Contents(IcebergContent content) => content switch
    {
        IcebergContent.PositionDeletes => "Positions of deleted rows",
        IcebergContent.EqualityDeletes => "Values of deleted rows",
        _ => "Rows",
    };

    /// <summary>Shortens a location.</summary>
    /// <param name="path">Location of a file.</param>
    /// <param name="location">Location of the table.</param>
    /// <returns>The part below the table.</returns>
    private static string Relative(string path, string location) => path.StartsWith($"{location}/", StringComparison.Ordinal) ? path[(location.Length + 1)..] : path;

    /// <summary>Writes a snapshot number without separators, because users copy it.</summary>
    /// <param name="id">Number.</param>
    /// <returns>Digits.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Id(long id) => id.ToString(CultureInfo.InvariantCulture);
}
