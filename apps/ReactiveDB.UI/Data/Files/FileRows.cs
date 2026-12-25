// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text;
using ReactiveDB.UI.Data.Files.Lake;

namespace ReactiveDB.UI.Data.Files;

/// <summary>Reads the rows of files that the engine does not read itself.</summary>
internal static class FileRows
{
    /// <summary>JSON objects examined before their columns are fixed.</summary>
    private const int JsonSample = 1024;

    /// <summary>Largest JSON object.</summary>
    private const int MaximumObjectBytes = 16 * 1024 * 1024;

    /// <summary>Length of the Arrow file signature.</summary>
    private const int MagicLength = 6;

    /// <summary>Gets the first bytes of an Arrow file, which distinguish it from an Arrow stream.</summary>
    private static ReadOnlySpan<byte> ArrowMagic => "ARROW1"u8;

    /// <summary>Reads the rows of a relation.</summary>
    /// <param name="origin">Files and the part of them that is wanted.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Rows.</returns>
    internal static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadAsync(FileOrigin origin, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (origin.Files.Count == 0)
        {
            await foreach (var row in Open(origin, cancellationToken).ConfigureAwait(false))
            {
                yield return row;
            }

            yield break;
        }

        foreach (var path in origin.Files)
        {
            var rows = FileGroup.WithPathAsync(Open(origin with { Path = path }, cancellationToken), path, origin.Group ?? new(), cancellationToken);
            await foreach (var row in rows.ConfigureAwait(false))
            {
                yield return row;
            }
        }
    }

    /// <summary>Reports whether an Arrow file starts with the signature of a file rather than a stream.</summary>
    /// <param name="stream">Seekable input at its beginning, which is where it stays.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Whether the file has a footer.</returns>
    internal static async ValueTask<bool> IsArrowFileAsync(Stream stream, CancellationToken cancellationToken)
    {
        var magic = new byte[MagicLength];
        var count = await stream.ReadAtLeastAsync(magic, magic.Length, false, cancellationToken).ConfigureAwait(false);
        stream.Position = 0;
        return count == magic.Length && magic.AsSpan().SequenceEqual(ArrowMagic);
    }

    /// <summary>Starts reading one file or lake table.</summary>
    /// <param name="origin">File and the part of it that is wanted.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Rows.</returns>
    /// <exception cref="NotSupportedException">Another reader is responsible for the format.</exception>
    private static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Open(FileOrigin origin, CancellationToken cancellationToken) => origin.Kind switch
    {
        FileKind.Json => JsonAsync(origin.Path, cancellationToken),
        FileKind.Parquet => ParquetAsync(origin, cancellationToken),
        FileKind.Avro => OwnedAsync(origin, Avro, cancellationToken),
        FileKind.Orc => OwnedAsync(origin, Orc, cancellationToken),
        FileKind.Arrow => ArrowAsync(origin.Path, cancellationToken),
        FileKind.Excel when origin.Table is { } table => ExcelTables.ReadAsync(origin.Path, table, cancellationToken),
        FileKind.Excel => ExcelRows.ReadAsync(origin.Path, origin.Sheet, origin.Range, cancellationToken),
        FileKind.Delta => DeltaAsync(origin, cancellationToken),
        FileKind.Iceberg => IcebergAsync(origin, cancellationToken),
        _ => throw new NotSupportedException("Text files are read by their own reader."),
    };

    /// <summary>Owns a file while its decoder runs.</summary>
    /// <param name="origin">File.</param>
    /// <param name="decode">Decoder.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> OwnedAsync(
        FileOrigin origin,
        Func<Stream, FileOrigin, CancellationToken, IAsyncEnumerable<IReadOnlyDictionary<string, object?>>> decode,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var stream = TableFiles.OpenShared(origin.Path);
        await foreach (var row in decode(stream, origin, cancellationToken).ConfigureAwait(false))
        {
            yield return row;
        }
    }

    /// <summary>Starts the Avro reader.</summary>
    /// <param name="stream">File.</param>
    /// <param name="origin">Schema of the result.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Avro(Stream stream, FileOrigin origin, CancellationToken cancellationToken) => origin.Schema is { } schema
        ? AvroFile.ReadResolvedLogicalAsync(stream, schema, cancellationToken)
        : AvroFile.ReadLogicalAsync(stream, cancellationToken);

    /// <summary>Starts the ORC reader.</summary>
    /// <param name="stream">File.</param>
    /// <param name="origin">Fields of the result.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Rows.</returns>
    private static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Orc(Stream stream, FileOrigin origin, CancellationToken cancellationToken) => origin.Fields switch
    {
        null => OrcFile.ReadAsync(stream, cancellationToken),
        { IsNested: true } fields => OrcFile.ReadAsync(stream, new OrcReadOptions { FieldPaths = fields.Paths }, cancellationToken),
        { } fields => OrcFile.ReadAsync(stream, new OrcReadOptions { Columns = Array.ConvertAll(fields.Paths, static path => path[0]) }, cancellationToken),
    };

    /// <summary>Reads chosen fields of a Parquet file.</summary>
    /// <param name="origin">File and fields.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ParquetAsync(FileOrigin origin, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var stream = TableFiles.OpenShared(origin.Path);
        var limits = FileLimits.Parquet(origin.Path);
        var rows = origin.Fields switch
        {
            null => Parquet.ReadAsync(stream, limits, cancellationToken),
            { Ids: { } ids } => Parquet.ReadByFieldIdAsync(stream, ids, limits, cancellationToken),
            { } fields => Parquet.QueryParquetAsync(stream, $"SELECT {Projection(fields)} FROM read_parquet('input')", limits, cancellationToken),
        };
        await foreach (var row in FileLimits.GuardAsync(rows, origin.Path, cancellationToken).ConfigureAwait(false))
        {
            yield return row;
        }
    }

    /// <summary>Writes chosen fields as SQL.</summary>
    /// <param name="fields">Fields.</param>
    /// <returns>The list after SELECT.</returns>
    private static string Projection(FileFields fields)
    {
        var output = new StringBuilder();
        foreach (var path in fields.Paths)
        {
            _ = output.Append(output.Length == 0 ? string.Empty : ", ").AppendJoin('.', Array.ConvertAll(path, Quoted));
            if (path.Length > 1)
            {
                _ = output.Append(" AS ").Append(Quoted(string.Join('.', path)));
            }
        }

        return output.ToString();
    }

    /// <summary>Writes a name as SQL.</summary>
    /// <param name="name">Name.</param>
    /// <returns>The quoted name.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static string Quoted(string name) => SqlName.Quote(name, '"', '"');

    /// <summary>Reads an Arrow file or stream.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ArrowAsync(string path, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var stream = TableFiles.OpenShared(path);
        var limits = FileLimits.Arrow(path);
        var rows = await IsArrowFileAsync(stream, cancellationToken).ConfigureAwait(false)
            ? ArrowIpc.ReadFileAsync(stream, limits, cancellationToken)
            : ArrowIpc.ReadStreamAsync(stream, limits, cancellationToken);
        await foreach (var row in FileLimits.GuardAsync(rows, path, cancellationToken).ConfigureAwait(false))
        {
            yield return ArrowValues.Convert(row);
        }
    }

    /// <summary>Reads JSON whose compression queries cannot remove.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> JsonAsync(string path, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var stream = FileCompression.Open(path);
        var rows = stream.QueryJsonAutoAsync(JsonSample, MaximumObjectBytes, $"SELECT * FROM {FileFormats.Function(path)}('input')", cancellationToken);
        await foreach (var row in rows.ConfigureAwait(false))
        {
            yield return row;
        }
    }

    /// <summary>Reads a Delta Lake version.</summary>
    /// <param name="origin">Table and version.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> DeltaAsync(FileOrigin origin, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var files = new TableFiles(origin.Path, string.Empty);
        var last = DeltaLog.Last(origin.Path);
        var snapshot = await DeltaLakeSnapshot.LoadAsync(origin.Point.Id ?? last, files.OpenAsync, cancellationToken).ConfigureAwait(false);
        await foreach (var row in snapshot.ReadAsync(files.OpenAsync, cancellationToken).ConfigureAwait(false))
        {
            yield return row;
        }
    }

    /// <summary>Reads an Iceberg snapshot and leaves out deleted rows.</summary>
    /// <param name="origin">Metadata file and snapshot.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Rows, or none before the first snapshot.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> IcebergAsync(FileOrigin origin, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var metadata = await IcebergMetadata.ReadAsync(origin.Path, cancellationToken).ConfigureAwait(false);
        if (metadata.Resolve(origin.Point) is not { } id)
        {
            yield break;
        }

        IcebergSnapshot? snapshot;
        await using (var stream = TableFiles.OpenShared(origin.Path))
        {
            snapshot = await IcebergTable.ReadSnapshotAsync(stream, id, cancellationToken).ConfigureAwait(false);
        }

        if (snapshot is null)
        {
            yield break;
        }

        var files = TableFiles.Iceberg(origin.Path, metadata.Location);
        var fields = new IcebergFields(metadata);
        var hasDeletedValues = await fields.PrepareAsync(snapshot.ManifestList, files, cancellationToken).ConfigureAwait(false);
        var rows = hasDeletedValues
            ? IcebergTable.ReadAsync(snapshot, files.OpenAsync, fields.Resolve, cancellationToken)
            : IcebergTable.ReadAsync(snapshot, files.OpenAsync, cancellationToken);
        await foreach (var row in rows.ConfigureAwait(false))
        {
            yield return row;
        }
    }
}
