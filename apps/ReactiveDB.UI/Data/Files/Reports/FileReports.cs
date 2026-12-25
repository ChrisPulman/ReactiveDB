// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Files.Reports;

/// <summary>Describes files and lake tables without reading all their rows.</summary>
internal static class FileReports
{
    /// <summary>Reads what the files of a relation tell about themselves.</summary>
    /// <param name="relation">Relation.</param>
    /// <param name="folder">Opened directory.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The overview and further lists.</returns>
    internal static Task<FileReport> ReadAsync(FileRelation relation, string folder, CancellationToken cancellationToken) => relation.Origin.Kind switch
    {
        _ when relation.Origin.Files.Count != 0 => Task.FromResult(GroupReport.Read(relation, folder)),
        FileKind.Text => TextReport.ReadAsync(relation, cancellationToken),
        FileKind.Json => JsonReport.ReadAsync(relation, cancellationToken),
        FileKind.Parquet => ParquetReport.ReadAsync(relation.Origin.Path, cancellationToken),
        FileKind.Avro => AvroReport.ReadAsync(relation.Origin, cancellationToken),
        FileKind.Orc => OrcReport.ReadAsync(relation.Origin.Path, cancellationToken),
        FileKind.Arrow => ArrowReport.ReadAsync(relation.Origin.Path, cancellationToken),
        FileKind.Excel => ExcelReport.ReadAsync(relation.Origin, cancellationToken),
        FileKind.Delta => DeltaReport.ReadAsync(relation.Origin, cancellationToken),
        _ => IcebergReport.ReadAsync(relation.Origin, cancellationToken),
    };

    /// <summary>Describes one file.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="format">Format name.</param>
    /// <returns>Names and values, to which each format adds more.</returns>
    internal static List<(string Name, object? Value)> File(string path, string format)
    {
        var file = new FileInfo(path);
        return
        [
            ("Format", format),
            ("File", file.Name),
            ("Folder", file.DirectoryName),
            ("Size", StatusText.Size(file.Length)),
            ("Changed", file.LastWriteTime),
        ];
    }

    /// <summary>Writes names and values as a list.</summary>
    /// <param name="title">Name in the list selector.</param>
    /// <param name="pairs">Names and values.</param>
    /// <returns>The list.</returns>
    internal static FileList Settings(string title, List<(string Name, string Value)> pairs) =>
        new(title, ["Name", "Value"], [.. pairs.ConvertAll(static pair => new object?[] { pair.Name, pair.Value })]);
}
