// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;

namespace ReactiveDB.UI.Data;

/// <summary>Recognizes data files and exposes them through the matching adapter.</summary>
internal static class FileFormats
{
    /// <summary>Length of the Arrow file signature.</summary>
    private const int MagicLength = 6;

    /// <summary>SQL functions that read text and Parquet files.</summary>
    private static readonly Dictionary<string, (string Function, string Name)> Functions = new(StringComparer.OrdinalIgnoreCase)
    {
        [".csv"] = ("read_csv_auto", "CSV"),
        [".tsv"] = ("read_csv_auto", "TSV"),
        [".json"] = ("read_json_auto", "JSON"),
        [".jsonl"] = ("read_ndjson_auto", "JSON Lines"),
        [".ndjson"] = ("read_ndjson_auto", "JSON Lines"),
        [".parquet"] = ("read_parquet", "Parquet"),
    };

    /// <summary>Formats read through row adapters.</summary>
    private static readonly Dictionary<string, (string Name, Func<string, CancellationToken, IAsyncEnumerable<IReadOnlyDictionary<string, object?>>> Read)> Rows =
        new(StringComparer.OrdinalIgnoreCase)
        {
            [".avro"] = ("Avro", static (path, token) => ReadAsync(path, AvroFile.ReadLogicalAsync, token)),
            [".orc"] = ("ORC", static (path, token) => ReadAsync(path, OrcFile.ReadAsync, token)),
            [".arrow"] = ("Arrow", static (path, token) => ReadAsync(path, ReadArrow, token)),
            [".arrows"] = ("Arrow", static (path, token) => ReadAsync(path, ReadArrow, token)),
            [".feather"] = ("Arrow", static (path, token) => ReadAsync(path, ReadArrow, token)),
            [".ipc"] = ("Arrow", static (path, token) => ReadAsync(path, ReadArrow, token)),
        };

    /// <summary>Gets the extensions of readable data files.</summary>
    internal static IReadOnlyList<string> Extensions { get; } = [.. Functions.Keys, ".xlsx", ".xlsm", .. Rows.Keys];

    /// <summary>Gets the first bytes of an Arrow file, which distinguish it from an Arrow stream.</summary>
    private static ReadOnlySpan<byte> ArrowMagic => "ARROW1"u8;

    /// <summary>Creates the SQL source for a file handled by the database engine.</summary>
    /// <param name="path">File path.</param>
    /// <returns>The table function call, or null for other formats.</returns>
    internal static string? SqlSource(string path) => Functions.TryGetValue(Path.GetExtension(path), out var format)
        ? $"{format.Function}({SqlName.Literal(Path.GetFileName(path))})"
        : null;

    /// <summary>Names the format of a file handled by the database engine.</summary>
    /// <param name="path">File path.</param>
    /// <returns>The format name.</returns>
    internal static string? SqlFormat(string path) => Functions.TryGetValue(Path.GetExtension(path), out var format) ? format.Name : null;

    /// <summary>Creates relations for a workbook or row file.</summary>
    /// <param name="path">Full file path.</param>
    /// <param name="cancellationToken">Stops discovery.</param>
    /// <returns>One relation for each worksheet or file.</returns>
    internal static async Task<List<FileRelation>> RelationsAsync(string path, CancellationToken cancellationToken)
    {
        var extension = Path.GetExtension(path);
        var stem = SqlName.Simple(Path.GetFileNameWithoutExtension(path), "file");
        if (Rows.TryGetValue(extension, out var format))
        {
            return [new(stem, format.Name, token => format.Read(path, token))];
        }

        if (!extension.StartsWith(".xls", StringComparison.OrdinalIgnoreCase) || extension.Length != ".xlsx".Length)
        {
            return [];
        }

        await using var stream = TableFiles.OpenShared(path);
        var sheets = await ExcelWorkbook.ReadSheetNamesAsync(stream, cancellationToken).ConfigureAwait(false);
        var names = SqlName.SimpleAll(sheets);
        var result = new List<FileRelation>(sheets.Count);
        for (var index = 0; index < names.Length; index++)
        {
            var sheet = sheets[index];
            result.Add(new(names[index], $"Excel · {sheet}", token => ExcelRows.ReadAsync(path, sheet, token)));
        }

        return result;
    }

    /// <summary>Opens a directory as a Delta Lake or Apache Iceberg table.</summary>
    /// <param name="directory">Full directory path.</param>
    /// <param name="cancellationToken">Stops discovery.</param>
    /// <returns>The table, or null for an ordinary directory.</returns>
    internal static async Task<FileRelation?> TableAsync(string directory, CancellationToken cancellationToken)
    {
        var name = SqlName.Simple(Path.GetFileName(directory), "table");
        var log = Path.Combine(directory, "_delta_log");
        if (Directory.Exists(log))
        {
            long version = -1;
            foreach (var file in Directory.EnumerateFiles(log, "*.json"))
            {
                version = Math.Max(version, Number(Path.GetFileNameWithoutExtension(file)));
            }

            var files = new TableFiles(directory, string.Empty);
            return new(name, $"Delta Lake · version {version}", token => DeltaAsync(version, files, token));
        }

        var metadata = Path.Combine(directory, "metadata");
        var latest = Directory.Exists(metadata)
            ? Directory.EnumerateFiles(metadata, "*.metadata.json").MaxBy(static file => (Number(Path.GetFileName(file)), File.GetLastWriteTimeUtc(file)))
            : null;
        return latest is null ? null : await IcebergAsync(latest, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Opens an Iceberg table at one metadata version.</summary>
    /// <param name="metadata">Full metadata JSON path.</param>
    /// <param name="cancellationToken">Stops discovery.</param>
    /// <returns>The table.</returns>
    internal static async Task<FileRelation> IcebergAsync(string metadata, CancellationToken cancellationToken)
    {
        var root = Path.GetDirectoryName(Path.GetDirectoryName(metadata)) ?? Path.GetPathRoot(metadata)!;
        var files = new TableFiles(root, await TableFiles.IcebergLocationAsync(metadata, cancellationToken).ConfigureAwait(false));
        return new(SqlName.Simple(Path.GetFileName(root), "table"), $"Iceberg · {Path.GetFileName(metadata)}", token => IcebergRowsAsync(metadata, files, token));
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

    /// <summary>Owns a file while its decoder runs.</summary>
    /// <param name="path">File path.</param>
    /// <param name="decode">Decoder.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Decoded rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadAsync(
        string path,
        Func<Stream, CancellationToken, IAsyncEnumerable<IReadOnlyDictionary<string, object?>>> decode,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var stream = TableFiles.OpenShared(path);
        await foreach (var row in decode(stream, cancellationToken).ConfigureAwait(false))
        {
            yield return row;
        }
    }

    /// <summary>Selects the Arrow container from its first bytes.</summary>
    /// <param name="stream">Seekable input.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Decoded rows.</returns>
    private static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadArrow(Stream stream, CancellationToken cancellationToken)
    {
        Span<byte> magic = stackalloc byte[MagicLength];
        var count = stream.ReadAtLeast(magic, magic.Length, false);
        stream.Position = 0;
        return count == magic.Length && magic.SequenceEqual(ArrowMagic)
            ? ArrowIpc.ReadFileAsync(stream, cancellationToken)
            : ArrowIpc.ReadStreamAsync(stream, cancellationToken);
    }

    /// <summary>Reads a Delta Lake version.</summary>
    /// <param name="version">Log version.</param>
    /// <param name="files">Confined resolver.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Table rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> DeltaAsync(
        long version,
        TableFiles files,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var snapshot = await DeltaLakeSnapshot.LoadAsync(version, files.OpenAsync, cancellationToken).ConfigureAwait(false);
        await foreach (var row in snapshot.ReadAsync(files.OpenAsync, cancellationToken).ConfigureAwait(false))
        {
            yield return row;
        }
    }

    /// <summary>Reads the current Iceberg snapshot.</summary>
    /// <param name="metadata">Metadata path.</param>
    /// <param name="files">Confined resolver.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Table rows, or none before the first snapshot.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> IcebergRowsAsync(
        string metadata,
        TableFiles files,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        IcebergSnapshot? snapshot;
        await using (var stream = TableFiles.OpenShared(metadata))
        {
            snapshot = await IcebergTable.ReadSnapshotAsync(stream, null, cancellationToken).ConfigureAwait(false);
        }

        if (snapshot is null)
        {
            yield break;
        }

        await foreach (var row in IcebergTable.ReadAsync(snapshot, files.OpenAsync, cancellationToken).ConfigureAwait(false))
        {
            yield return row;
        }
    }
}
