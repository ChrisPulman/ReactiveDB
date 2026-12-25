// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Globalization;
using ReactiveDB.UI.Data.Files;
using ReactiveDB.UI.Data.Files.Lake;

namespace ReactiveDB.UI.Data;

/// <summary>Recognizes data files and exposes them through the matching adapter.</summary>
internal static class FileFormats
{
    /// <summary>Extension of plain text, which is only listed in directories when it holds a table.</summary>
    private const string TextExtension = ".txt";

    /// <summary>Function that reads delimited text.</summary>
    private const string TextFunction = "read_csv_auto";

    /// <summary>Function that reads JSON documents.</summary>
    private const string JsonFunction = "read_json_auto";

    /// <summary>Function that reads lines of JSON.</summary>
    private const string LinesFunction = "read_ndjson_auto";

    /// <summary>Name of the Arrow format.</summary>
    private const string ArrowName = "Arrow";

    /// <summary>Formats by extension. The function is empty when the application decodes the files.</summary>
    private static readonly FrozenDictionary<string, (FileKind Kind, string Name, string Function)> Formats = new Dictionary<string, (FileKind Kind, string Name, string Function)>
    {
        [".csv"] = (FileKind.Text, "CSV", TextFunction),
        [".tsv"] = (FileKind.Text, "TSV", TextFunction),
        [TextExtension] = (FileKind.Text, "Text", TextFunction),
        [".json"] = (FileKind.Json, "JSON", JsonFunction),
        [".jsonl"] = (FileKind.Json, "JSON Lines", LinesFunction),
        [".ndjson"] = (FileKind.Json, "JSON Lines", LinesFunction),
        [".parquet"] = (FileKind.Parquet, "Parquet", "read_parquet"),
        [".xlsx"] = (FileKind.Excel, "Excel", string.Empty),
        [".xlsm"] = (FileKind.Excel, "Excel", string.Empty),
        [".avro"] = (FileKind.Avro, "Avro", string.Empty),
        [".orc"] = (FileKind.Orc, "ORC", string.Empty),
        [".arrow"] = (FileKind.Arrow, ArrowName, string.Empty),
        [".arrows"] = (FileKind.Arrow, ArrowName, string.Empty),
        [".feather"] = (FileKind.Arrow, ArrowName, string.Empty),
        [".ipc"] = (FileKind.Arrow, ArrowName, string.Empty),
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets the extensions of readable data files.</summary>
    internal static IReadOnlyList<string> Extensions { get; } = [.. Formats.Keys.Order(StringComparer.Ordinal), .. FileCompression.Extensions];

    /// <summary>Creates the SQL source for a file handled by the database engine.</summary>
    /// <param name="path">Path relative to the opened directory.</param>
    /// <returns>The table function call, or null for other formats.</returns>
    internal static string? SqlSource(string path) => Formats.TryGetValue(FileCompression.DataExtension(path), out var format) && format.Function.Length != 0 && FileCompression.IsReadInPlace(path)
        ? $"{format.Function}({FilePattern.Literal(path)})"
        : null;

    /// <summary>Gets the SQL function that reads a file.</summary>
    /// <param name="path">File path or pattern.</param>
    /// <returns>The function, or an empty string when the application decodes the format.</returns>
    internal static string Function(string path) => Formats.TryGetValue(FileCompression.DataExtension(path), out var format) ? format.Function : string.Empty;

    /// <summary>Gets the format of a file.</summary>
    /// <param name="path">File path or pattern.</param>
    /// <returns>The format, or null when the extension is unknown.</returns>
    internal static FileKind? Kind(string path) => Formats.TryGetValue(FileCompression.DataExtension(path), out var format) ? format.Kind : null;

    /// <summary>Gets the name of the format of a file.</summary>
    /// <param name="path">File path or pattern.</param>
    /// <returns>The name, or an empty string when the extension is unknown.</returns>
    internal static string Name(string path) => Formats.TryGetValue(FileCompression.DataExtension(path), out var format) ? format.Name : string.Empty;

    /// <summary>Reports whether a file has a known format. The file is not opened.</summary>
    /// <param name="path">File path.</param>
    /// <returns>Whether it can be read.</returns>
    internal static bool IsSupported(string path) =>
        Kind(path) is { } kind && (kind is FileKind.Text or FileKind.Json || FileCompression.Method(path) is null);

    /// <summary>Reports whether a file holds delimited text.</summary>
    /// <param name="path">File path.</param>
    /// <returns>Whether text options apply to it.</returns>
    internal static bool IsText(string path) => Kind(path) is FileKind.Text;

    /// <summary>Gets the extension that files read as one table have in common.</summary>
    /// <param name="path">File path.</param>
    /// <returns>The extension with its compression, or null when files of this format are not combined.</returns>
    internal static string? GroupExtension(string path)
    {
        var extension = FileCompression.DataExtension(path);
        return SqlSource(path) is null || extension.Equals(TextExtension, StringComparison.OrdinalIgnoreCase)
            ? null
            : path[(path.Length - extension.Length - (FileCompression.Method(path) is null ? 0 : Path.GetExtension(path).Length))..];
    }

    /// <summary>Creates relations for one file.</summary>
    /// <param name="path">Full file path.</param>
    /// <param name="relative">Path relative to the opened directory.</param>
    /// <param name="examine">Whether the file is opened to learn more about it.</param>
    /// <param name="cancellationToken">Stops discovery.</param>
    /// <returns>One relation for each worksheet, named range or file.</returns>
    internal static async Task<IReadOnlyList<FileRelation>> RelationsAsync(string path, string relative, bool examine, CancellationToken cancellationToken)
    {
        if (!IsSupported(path))
        {
            return [];
        }

        var (kind, name, _) = Formats[FileCompression.DataExtension(path)];
        var origin = new FileOrigin(kind, path);
        return kind switch
        {
            FileKind.Text => [await TextAsync(origin, relative, examine, cancellationToken).ConfigureAwait(false)],
            FileKind.Excel => await ExcelRows.RelationsAsync(path, cancellationToken).ConfigureAwait(false),
            FileKind.Json or FileKind.Parquet when SqlSource(relative) is { } source => [new(relative, name, source, null)
            {
                Origin = origin,
                Rows = examine && kind is FileKind.Parquet ? await FileCount.ReadAsync(origin, cancellationToken).ConfigureAwait(false) : null,
            }],
            FileKind.Json => [FileRelation.Decoded(relative, SqlName.Simple(FileCompression.Stem(path), "file"), name, origin)],
            _ => [FileRelation.Decoded(SqlName.Simple(FileCompression.Stem(path), "file"), name, origin)],
        };
    }

    /// <summary>Creates a relation that reads several files as one table.</summary>
    /// <param name="group">Pattern and opened directory.</param>
    /// <param name="files">Matching files.</param>
    /// <param name="cancellationToken">Stops discovery.</param>
    /// <returns>The relation, or null when the text files cannot be read in place.</returns>
    internal static async Task<FileRelation?> GroupAsync(GroupOptions group, List<string> files, CancellationToken cancellationToken)
    {
        var options = group with { HasPartitions = files.Exists(file => FileGroup.Partitions(Path.GetRelativePath(group.Folder, file)).Count != 0) };
        var isReadable = !IsText(files[0]) || (await TextSniffer.DetectAsync(files[0], cancellationToken).ConfigureAwait(false)).Options.Encoding is TextEncoding.Utf8;
        return isReadable ? await FileGroup.CreateAsync(group.Pattern, files, options, cancellationToken).ConfigureAwait(false) : null;
    }

    /// <summary>Reports whether a directory is a Delta Lake or Apache Iceberg table.</summary>
    /// <param name="directory">Full directory path.</param>
    /// <returns>Whether it holds the metadata of one.</returns>
    internal static bool IsTable(string directory) => Directory.Exists(Path.Combine(directory, DeltaLog.Folder)) || IcebergMetadataFile(directory) is not null;

    /// <summary>Opens a directory as a Delta Lake or Apache Iceberg table.</summary>
    /// <param name="directory">Full directory path.</param>
    /// <param name="cancellationToken">Stops discovery.</param>
    /// <returns>The table, or null for an ordinary directory.</returns>
    internal static async Task<FileRelation?> TableAsync(string directory, CancellationToken cancellationToken)
    {
        if (Directory.Exists(Path.Combine(directory, DeltaLog.Folder)))
        {
            var name = SqlName.Simple(Path.GetFileName(directory), "table");
            return FileRelation.Decoded(name, $"Delta Lake · version {DeltaLog.Newest(directory)}", new(FileKind.Delta, directory));
        }

        return IcebergMetadataFile(directory) is { } latest ? await IcebergAsync(latest, cancellationToken).ConfigureAwait(false) : null;
    }

    /// <summary>Opens an Iceberg table at one metadata version.</summary>
    /// <param name="metadata">Full metadata JSON path.</param>
    /// <param name="cancellationToken">Stops discovery.</param>
    /// <returns>The table.</returns>
    internal static async Task<FileRelation> IcebergAsync(string metadata, CancellationToken cancellationToken)
    {
        // A damaged file is reported at once instead of by the first query.
        var table = await IcebergMetadata.ReadAsync(metadata, cancellationToken).ConfigureAwait(false);
        var rows = table.Current is { } id ? table.Snapshots.Find(snapshot => snapshot.Id == id)?.Rows : 0;
        var name = SqlName.Simple(Path.GetFileName(TableFiles.IcebergRoot(metadata)), "table");
        return FileRelation.Decoded(name, $"Iceberg · {Path.GetFileName(metadata)}", new(FileKind.Iceberg, metadata)) with { Rows = rows };
    }

    /// <summary>Finds the newest metadata of an Iceberg table.</summary>
    /// <param name="directory">Full directory path.</param>
    /// <returns>The file, or null for another directory.</returns>
    private static string? IcebergMetadataFile(string directory)
    {
        var metadata = Path.Combine(directory, "metadata");
        return Directory.Exists(metadata)
            ? Directory.EnumerateFiles(metadata, "*.metadata.json").MaxBy(static file => (Number(Path.GetFileName(file)), File.GetLastWriteTimeUtc(file)))
            : null;
    }

    /// <summary>Creates a relation for delimited text.</summary>
    /// <param name="origin">File.</param>
    /// <param name="relative">Path relative to the opened directory.</param>
    /// <param name="examine">Whether the delimiter is detected now. Otherwise every query detects it.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The relation.</returns>
    private static async Task<FileRelation> TextAsync(FileOrigin origin, string relative, bool examine, CancellationToken cancellationToken)
    {
        var path = origin.Path;
        var canBeProse = FileCompression.DataExtension(path).Equals(TextExtension, StringComparison.OrdinalIgnoreCase);
        var (options, isTable) = examine || canBeProse || !FileCompression.IsReadInPlace(path)
            ? await TextSniffer.DetectAsync(path, cancellationToken).ConfigureAwait(false)
            : new(TextOptions.Default, true);
        var text = new TextFile(FilePattern.Literal(relative), path, string.Empty, options, options) { IsTable = isTable || !canBeProse, IsExamined = examine || canBeProse };
        return FileRelation.FromText(relative, Name(path), text, origin);
    }

    /// <summary>Reads the leading version number of a metadata file.</summary>
    /// <param name="name">File name such as <c>v3.metadata.json</c> or <c>00003-id.metadata.json</c>.</param>
    /// <returns>The version, or -1.</returns>
    private static long Number(string name)
    {
        var digits = name.AsSpan().TrimStart('v');
        var end = digits.IndexOfAnyExceptInRange('0', '9');
        return long.TryParse(end < 0 ? digits : digits[..end], NumberStyles.None, CultureInfo.InvariantCulture, out var version) ? version : -1;
    }
}
