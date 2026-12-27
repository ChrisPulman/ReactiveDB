// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Traverses snapshot manifests through caller-controlled streams.</summary>
public static partial class IcebergTable
{
    /// <summary>Manifest entry status for removed files.</summary>
    private const int DeletedEntryStatus = 2;

    /// <summary>Default decoder shared by descriptor and row scans.</summary>
    private static readonly Func<Stream, CancellationToken, IAsyncEnumerable<IReadOnlyDictionary<string, object?>>> ManifestDecoder = AvroFile.ReadAsync;

    /// <summary>Reads live data descriptors using the built-in Avro container decoder.</summary>
    /// <param name="snapshot">Selected snapshot.</param>
    /// <param name="resolver">Caller-controlled stream resolver.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Live data descriptors.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<IcebergDataFile> ReadDataFilesAsync(
        IcebergSnapshot snapshot,
        Func<string, CancellationToken, ValueTask<Stream>> resolver,
        CancellationToken cancellationToken) =>
        ReadDataFilesAsync(snapshot, resolver, ManifestDecoder, cancellationToken);

    /// <summary>Reads live descriptors with a caller-supplied Avro decoder.</summary>
    /// <param name="snapshot">Selected snapshot.</param>
    /// <param name="resolver">Stream resolver.</param>
    /// <param name="readRecords">Record decoder.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Live data descriptors.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    public static IAsyncEnumerable<IcebergDataFile> ReadDataFilesAsync(
        IcebergSnapshot snapshot,
        Func<string, CancellationToken, ValueTask<Stream>> resolver,
        Func<Stream, CancellationToken, IAsyncEnumerable<IReadOnlyDictionary<string, object?>>> readRecords,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(resolver);
        ArgumentNullException.ThrowIfNull(readRecords);
        return ReadDataFilesCoreAsync(snapshot, resolver, readRecords, cancellationToken);
    }

    /// <summary>Reads Parquet, Avro and ORC rows from a selected snapshot through caller-controlled streams.</summary>
    /// <param name="snapshot">Selected snapshot.</param>
    /// <param name="resolver">Resolver for manifest and data streams, disposed after use.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Rows from all live data files.</returns>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadAsync(
        IcebergSnapshot snapshot,
        Func<string, CancellationToken, ValueTask<Stream>> resolver,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(resolver);
        return ReadRowsAsync(snapshot, resolver, new(), cancellationToken);
    }

    /// <summary>Applies position and equality deletes using file-specific schema mappings.</summary>
    /// <param name="snapshot">Selected snapshot.</param>
    /// <param name="resolver">Resolves caller-authorized streams.</param>
    /// <param name="resolveField">Maps a file path and stable field ID to nested physical names. Return null only for fields absent from older data files.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Rows visible at the selected snapshot.</returns>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadAsync(
        IcebergSnapshot snapshot,
        Func<string, CancellationToken, ValueTask<Stream>> resolver,
        Func<string, int, IReadOnlyList<string>?> resolveField,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(resolver);
        ArgumentNullException.ThrowIfNull(resolveField);
        return ReadRowsAsync(snapshot, resolver, new() { ResolveField = resolveField }, cancellationToken);
    }

    /// <summary>Reads rows with optional equality delete mappings and row lineage.</summary>
    /// <param name="snapshot">Selected snapshot.</param>
    /// <param name="options">Scan options.</param>
    /// <param name="resolver">Resolves caller-authorized streams.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Rows visible at the selected snapshot.</returns>
    /// <exception cref="NotSupportedException">Row lineage requires a snapshot read from version 3 metadata.</exception>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadAsync(
        IcebergSnapshot snapshot,
        IcebergReadOptions options,
        Func<string, CancellationToken, ValueTask<Stream>> resolver,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(resolver);
        ArgumentNullException.ThrowIfNull(options);
        if (snapshot.Layout is null && (options.IncludeRowId || options.IncludeLastUpdatedSequenceNumber))
        {
            throw new NotSupportedException("Iceberg row lineage requires metadata format version 3.");
        }

        return ReadRowsAsync(snapshot, resolver, options, cancellationToken);
    }

    /// <summary>Filters physical rows using the complete delete indexes.</summary>
    /// <param name="snapshot">Selected snapshot.</param>
    /// <param name="resolver">Stream resolver.</param>
    /// <param name="options">Scan options.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Surviving rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadRowsAsync(
        IcebergSnapshot snapshot,
        Func<string, CancellationToken, ValueTask<Stream>> resolver,
        IcebergReadOptions options,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var equality = options.ResolveField is null ? null : new IcebergEqualityIndex(options.ResolveField);
        var index = new IcebergPositionIndex();
        var vectors = new Dictionary<string, IcebergDeletionVector>(StringComparer.Ordinal);
        var puffin = new IcebergPuffin(resolver);
        var isSql = options.HasSqlValues && snapshot.Layout is null;
        var decoder = snapshot.Layout is null ? ManifestDecoder : AvroFile.ReadLogicalAsync;
        await foreach (var item in ScanFilesAsync(snapshot, resolver, decoder, new(index, equality, vectors, cancellationToken)).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var deletions = await puffin.LoadAsync(FindVector(vectors, item), cancellationToken).ConfigureAwait(false);
            var filter = new RowFilter(
                equality?.Bind(item.File.Path, item.Sequence, item.Partition),
                deletions is null ? index.Find(item.File.Path, item.Partition) : null,
                deletions,
                item.Sequence);
            await using var stream = await resolver(item.File.Path, cancellationToken).ConfigureAwait(false);
            var reader = new RowReader(await ProjectAsync(snapshot.Layout, item, stream, cancellationToken).ConfigureAwait(false), options, item, snapshot.Layout?.FirstRowId is not null);
            await foreach (var row in DecodeRows(item.File.Format, stream, isSql, cancellationToken).ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (reader.Read(row, filter) is { } record)
                {
                    yield return record;
                }
            }

            reader.Complete(deletions);
        }
    }

    /// <summary>Binds the selected schema to one data file.</summary>
    /// <param name="layout">Selected schema, or null for physical rows.</param>
    /// <param name="item">Data file.</param>
    /// <param name="stream">Open data file.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>The projection of the physical rows, or null.</returns>
    /// <exception cref="FormatException">The file does not match its manifest.</exception>
    private static async ValueTask<IcebergProjection?> ProjectAsync(IcebergLayout? layout, ScanFile item, Stream stream, CancellationToken cancellationToken)
    {
        if (layout is null)
        {
            return null;
        }

        var names = await IcebergFileFields.ReadAsync(item.File.Format, stream, cancellationToken).ConfigureAwait(false);
        return new(layout.Columns, names, ReadConstants(layout, item, names));
    }

    /// <summary>Gets identity partition values for columns that the file does not contain.</summary>
    /// <param name="layout">Selected partition specifications.</param>
    /// <param name="item">Data file.</param>
    /// <param name="names">Physical names by field identifier.</param>
    /// <returns>Values by source field identifier.</returns>
    /// <exception cref="FormatException">The manifest does not match its partition specification.</exception>
    private static Dictionary<int, object?> ReadConstants(IcebergLayout layout, in ScanFile item, Dictionary<int, string> names)
    {
        if (!layout.Partitions.TryGetValue(item.Specification, out var fields))
        {
            throw new FormatException("An Iceberg manifest uses an unknown partition specification.");
        }

        var result = new Dictionary<int, object?>();
        foreach (var field in fields)
        {
            if (names.ContainsKey(field.Key))
            {
                continue;
            }

            if (item.PartitionValues is null || !item.PartitionValues.TryGetValue(field.Value, out var value))
            {
                throw new FormatException($"An Iceberg manifest does not contain the partition value '{field.Value}'.");
            }

            result.Add(field.Key, value);
        }

        return result;
    }

    /// <summary>Enumerates live data files, rejecting delete manifests and unsupported formats.</summary>
    /// <param name="snapshot">Selected snapshot.</param>
    /// <param name="resolver">Opens opaque metadata paths; returned streams are disposed after use.</param>
    /// <param name="readRecords">Avro object container record decoder.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Live data file descriptors.</returns>
    /// <exception cref="NotSupportedException">Deletes or unknown formats are present.</exception>
    /// <exception cref="FormatException">A manifest field is invalid or a live path repeats.</exception>
    private static async IAsyncEnumerable<IcebergDataFile> ReadDataFilesCoreAsync(
        IcebergSnapshot snapshot,
        Func<string, CancellationToken, ValueTask<Stream>> resolver,
        Func<Stream, CancellationToken, IAsyncEnumerable<IReadOnlyDictionary<string, object?>>> readRecords,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var item in ScanFilesAsync(snapshot, resolver, readRecords, new(null, null, null, cancellationToken)).ConfigureAwait(false))
        {
            yield return item.File;
        }
    }

    /// <summary>Rejects delete manifest content.</summary>
    /// <param name="manifest">Manifest descriptor.</param>
    /// <exception cref="NotSupportedException">Content is not data.</exception>
    private static void ValidateManifestContent(IReadOnlyDictionary<string, object?> manifest)
    {
        if (manifest.ContainsKey("content") && ManifestInteger(manifest, "content") != 0)
        {
            throw new NotSupportedException("Unexpected delete file inside an Iceberg data manifest.");
        }
    }

    /// <summary>Decodes an added or existing file; removed entries are ignored.</summary>
    /// <param name="entry">Manifest entry.</param>
    /// <param name="deletes">Whether this is a delete manifest.</param>
    /// <returns>Live data descriptor or null.</returns>
    /// <exception cref="FormatException">The entry is malformed.</exception>
    /// <exception cref="NotSupportedException">Deletes or an unsupported format are present.</exception>
    private static IReadOnlyDictionary<string, object?>? LiveFile(IReadOnlyDictionary<string, object?> entry, bool deletes)
    {
        var status = ManifestInteger(entry, "status");
        if (status == DeletedEntryStatus)
        {
            return null;
        }

        if (status is not (0 or 1) || !entry.TryGetValue("data_file", out var value) || value is not IReadOnlyDictionary<string, object?> file)
        {
            throw new FormatException("Invalid Iceberg manifest entry.");
        }

        if (deletes)
        {
            ValidateDeleteFile(file);
        }
        else
        {
            ValidateManifestContent(file);
        }

        return file;
    }

    /// <summary>Reads a validated live descriptor.</summary>
    /// <param name="file">File record.</param>
    /// <returns>Descriptor with its physical encoding.</returns>
    private static IcebergDataFile Descriptor(IReadOnlyDictionary<string, object?> file)
    {
        var format = DataFormat(ManifestText(file, "file_format"));
        return new(ManifestText(file, "file_path"), ManifestInteger(file, "record_count"), ManifestInteger(file, "file_size_in_bytes")) { Format = format };
    }

    /// <summary>Uses only the manifest encoding, independently of the resolver key.</summary>
    /// <param name="value">Manifest file format.</param>
    /// <returns>Supported row decoder format.</returns>
    /// <exception cref="NotSupportedException">The data file format is unsupported.</exception>
    private static IcebergFileFormat DataFormat(string value)
    {
        if (value.Equals("PARQUET", StringComparison.OrdinalIgnoreCase))
        {
            return IcebergFileFormat.Parquet;
        }

        if (value.Equals("AVRO", StringComparison.OrdinalIgnoreCase))
        {
            return IcebergFileFormat.Avro;
        }

        return value.Equals("ORC", StringComparison.OrdinalIgnoreCase)
            ? IcebergFileFormat.Orc
            : throw new NotSupportedException("Unsupported Iceberg data file format.");
    }

    /// <summary>Reads a nonnegative manifest integer.</summary>
    /// <param name="record">Record.</param>
    /// <param name="name">Field.</param>
    /// <returns>Integer.</returns>
    /// <exception cref="FormatException">The field is invalid.</exception>
    private static long ManifestInteger(IReadOnlyDictionary<string, object?> record, string name)
    {
        if (!record.TryGetValue(name, out var value))
        {
            throw new FormatException($"Missing Iceberg manifest field '{name}'.");
        }

        var number = value switch { int integer => integer, long integer => integer, _ => -1L };
        return number >= 0 ? number : throw new FormatException($"Invalid Iceberg manifest integer '{name}'.");
    }

    /// <summary>Reads nonempty manifest text.</summary>
    /// <param name="record">Record.</param>
    /// <param name="name">Field.</param>
    /// <returns>Text.</returns>
    /// <exception cref="FormatException">The field is invalid.</exception>
    private static string ManifestText(IReadOnlyDictionary<string, object?> record, string name) =>
        record.TryGetValue(name, out var value) && value is string { Length: > 0 } text ? text : throw new FormatException($"Invalid Iceberg manifest string '{name}'.");
}
