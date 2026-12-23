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
        ReadDataFilesAsync(snapshot, resolver, AvroFile.ReadAsync, cancellationToken);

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
    public static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadAsync(
        IcebergSnapshot snapshot,
        Func<string, CancellationToken, ValueTask<Stream>> resolver,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var file in ReadDataFilesAsync(snapshot, resolver, cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            await using var stream = await resolver(file.Path, cancellationToken).ConfigureAwait(false);
            var rows = file.Format switch
            {
                IcebergFileFormat.Avro => AvroFile.ReadLogicalAsync(stream, cancellationToken),
                IcebergFileFormat.Orc => OrcFile.ReadAsync(stream, cancellationToken),
                _ => Parquet.ReadAsync(stream, cancellationToken),
            };

            await foreach (var row in rows.ConfigureAwait(false))
            {
                yield return row;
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
        cancellationToken.ThrowIfCancellationRequested();
        var manifests = new List<string>();
        await using (var list = await resolver(snapshot.ManifestList, cancellationToken).ConfigureAwait(false))
        {
            await foreach (var manifest in readRecords(list, cancellationToken).WithCancellation(cancellationToken).ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                ValidateManifestContent(manifest);
                manifests.Add(ManifestText(manifest, "manifest_path"));
            }
        }

        // A delete manifest can occur after data manifests and invalidate rows from any of them.
        var paths = new HashSet<string>(StringComparer.Ordinal);
        foreach (var path in manifests)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await using var stream = await resolver(path, cancellationToken).ConfigureAwait(false);
            await foreach (var entry in readRecords(stream, cancellationToken).WithCancellation(cancellationToken).ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var file = LiveFile(entry);
                if (file is null)
                {
                    continue;
                }

                if (!paths.Add(file.Path))
                {
                    throw new FormatException("Duplicate live Iceberg data file path.");
                }

                yield return file;
            }
        }
    }

    /// <summary>Rejects delete manifest content.</summary>
    /// <param name="manifest">Manifest descriptor.</param>
    /// <exception cref="NotSupportedException">Content is not data.</exception>
    private static void ValidateManifestContent(IReadOnlyDictionary<string, object?> manifest)
    {
        if (manifest.ContainsKey("content") && ManifestInteger(manifest, "content") != 0)
        {
            throw new NotSupportedException("Iceberg delete manifests are unsupported.");
        }
    }

    /// <summary>Decodes an added or existing file; removed entries are ignored.</summary>
    /// <param name="entry">Manifest entry.</param>
    /// <returns>Live data descriptor or null.</returns>
    /// <exception cref="FormatException">The entry is malformed.</exception>
    /// <exception cref="NotSupportedException">Deletes or an unsupported format are present.</exception>
    private static IcebergDataFile? LiveFile(IReadOnlyDictionary<string, object?> entry)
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

        ValidateManifestContent(file);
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
