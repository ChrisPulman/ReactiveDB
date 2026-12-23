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
        return ReadRowsAsync(snapshot, resolver, null, cancellationToken);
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
        return ReadRowsAsync(snapshot, resolver, resolveField, cancellationToken);
    }

    /// <summary>Filters physical rows using the complete delete indexes.</summary>
    /// <param name="snapshot">Selected snapshot.</param>
    /// <param name="resolver">Stream resolver.</param>
    /// <param name="resolveField">Optional file-specific schema mapping.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Surviving rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadRowsAsync(
        IcebergSnapshot snapshot,
        Func<string, CancellationToken, ValueTask<Stream>> resolver,
        Func<string, int, IReadOnlyList<string>?>? resolveField,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var equality = resolveField is null ? null : new IcebergEqualityIndex(resolveField);
        var index = new IcebergPositionIndex();
        await foreach (var item in ScanFilesAsync(snapshot, resolver, ManifestDecoder, new(index, equality, cancellationToken)).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var matches = equality?.Bind(item.File.Path, item.Sequence, item.Partition);
            var positions = index.Find(item.File.Path, item.Partition);
            await using var stream = await resolver(item.File.Path, cancellationToken).ConfigureAwait(false);
            long position = 0;
            await foreach (var row in DecodeRows(item.File.Format, stream, cancellationToken).ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if ((positions is null || !positions.TryGetValue(position, out var sequence) || sequence < item.Sequence)
                    && !IcebergEqualityIndex.Matches(matches, row))
                {
                    yield return row;
                }

                position++;
            }
        }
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
        await foreach (var item in ScanFilesAsync(snapshot, resolver, readRecords, new(null, null, cancellationToken)).ConfigureAwait(false))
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
