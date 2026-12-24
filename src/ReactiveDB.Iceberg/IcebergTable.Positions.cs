// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Plans position deletes before opening snapshot data.</summary>
public static partial class IcebergTable
{
    /// <summary>Content kind in manifests and files.</summary>
    private const string ContentField = "content";

    /// <summary>Iceberg equality delete content code.</summary>
    private const int EqualityDeletes = 2;

    /// <summary>Manifest and entry data sequence field.</summary>
    private const string SequenceField = "sequence_number";

    /// <summary>Reads delete manifests first without changing the order of data manifests.</summary>
    /// <param name="snapshot">Selected snapshot.</param>
    /// <param name="resolver">Caller-authorized stream resolver.</param>
    /// <param name="readRecords">Manifest decoder.</param>
    /// <param name="scan">Parent enumeration state including its combined cancellation token.</param>
    /// <returns>Live data files with sequence and partition identity.</returns>
    private static async IAsyncEnumerable<ScanFile> ScanFilesAsync(
        IcebergSnapshot snapshot,
        Func<string, CancellationToken, ValueTask<Stream>> resolver,
        Func<Stream, CancellationToken, IAsyncEnumerable<IReadOnlyDictionary<string, object?>>> readRecords,
        ScanContext scan)
    {
        var (index, _, token) = scan;
        token.ThrowIfCancellationRequested();
        var data = new List<ScanManifest>();
        var deletes = new List<ScanManifest>();
        await using (var list = await resolver(snapshot.ManifestList, token).ConfigureAwait(false))
        {
            await foreach (var row in readRecords(list, token).WithCancellation(token).ConfigureAwait(false))
            {
                token.ThrowIfCancellationRequested();
                var manifest = ParseManifest(row, index is not null);
                (manifest.Deletes ? deletes : data).Add(manifest);
            }
        }

        var paths = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < deletes.Count + data.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var manifest = i < deletes.Count ? deletes[i] : data[i - deletes.Count];
            await using var stream = await resolver(manifest.Path, token).ConfigureAwait(false);
            await foreach (var entry in readRecords(stream, token).WithCancellation(token).ConfigureAwait(false))
            {
                token.ThrowIfCancellationRequested();
                if (LiveFile(entry, manifest.Deletes) is not { } file)
                {
                    continue;
                }

                var item = PlanFile(entry, file, manifest, paths);
                if (manifest.Deletes)
                {
                    await IndexDeletesAsync(scan, file, item, resolver).ConfigureAwait(false);
                }
                else
                {
                    yield return item;
                }
            }
        }
    }

    /// <summary>Validates the descriptor and selects the planning phase.</summary>
    /// <param name="row">Manifest list row.</param>
    /// <param name="allowDeletes">Whether the consumer can filter deleted positions.</param>
    /// <returns>Manifest with inheritance metadata.</returns>
    /// <exception cref="NotSupportedException">Unsupported content.</exception>
    private static ScanManifest ParseManifest(IReadOnlyDictionary<string, object?> row, bool allowDeletes)
    {
        const string spec = "partition_spec_id";
        var content = row.ContainsKey(ContentField) ? ManifestInteger(row, ContentField) : 0;
        if (content > 1 || (content == 1 && !allowDeletes))
        {
            throw new NotSupportedException("This Iceberg scan cannot apply the manifest content.");
        }

        var sequence = content == 1 || row.ContainsKey(SequenceField) ? ManifestInteger(row, SequenceField) : 0;
        var specId = row.ContainsKey(spec) ? ManifestInteger(row, spec) : 0;
        return new(ManifestText(row, "manifest_path"), content == 1, sequence, specId);
    }

    /// <summary>Resolves the data sequence and partition for one live file.</summary>
    /// <param name="entry">Manifest entry.</param>
    /// <param name="file">Nested file record.</param>
    /// <param name="manifest">Parent manifest.</param>
    /// <param name="paths">Live file identities.</param>
    /// <returns>Resolved file.</returns>
    /// <exception cref="FormatException">A path repeats or an entry is malformed.</exception>
    private static ScanFile PlanFile(IReadOnlyDictionary<string, object?> entry, IReadOnlyDictionary<string, object?> file, in ScanManifest manifest, HashSet<string> paths)
    {
        var descriptor = Descriptor(file);
        if (!paths.Add(descriptor.Path))
        {
            throw new FormatException("Duplicate live Iceberg file path.");
        }

        var sequence = manifest.Sequence;
        if (entry.GetValueOrDefault(SequenceField) is not null)
        {
            sequence = ManifestInteger(entry, SequenceField);
        }
        else if (sequence != 0 && ManifestInteger(entry, "status") != 1)
        {
            throw new FormatException("Only new Iceberg entries may inherit a nonzero data sequence.");
        }

        var partition = file.GetValueOrDefault("partition");
        if (partition is not null and not IReadOnlyDictionary<string, object?>)
        {
            throw new FormatException("Invalid Iceberg partition.");
        }

        return new(descriptor, sequence, new(manifest.Spec, (IReadOnlyDictionary<string, object?>?)partition));
    }

    /// <summary>Checks the type before loading any delete rows.</summary>
    /// <param name="file">Delete file record.</param>
    /// <exception cref="FormatException">The record does not describe a delete file.</exception>
    private static void ValidateDeleteFile(IReadOnlyDictionary<string, object?> file)
    {
        switch (ManifestInteger(file, ContentField))
        {
            case 1 or EqualityDeletes:
                return;
            default:
                throw new FormatException("Invalid Iceberg delete file content.");
        }
    }

    /// <summary>Binds a delete file using its stable field identifiers.</summary>
    /// <param name="index">Index configured by the schema-aware overload.</param>
    /// <param name="item">File metadata.</param>
    /// <param name="file">Manifest file record.</param>
    /// <returns>Writer for the delete keys.</returns>
    /// <exception cref="NotSupportedException">The caller did not supply a field resolver.</exception>
    private static IcebergEqualityIndex.Writer PrepareEquality(IcebergEqualityIndex? index, in ScanFile item, IReadOnlyDictionary<string, object?> file)
    {
        if (index is null)
        {
            throw new NotSupportedException("Iceberg equality deletes require a file-specific field resolver.");
        }

        return index.Prepare(item.File, IcebergEqualityIds.Parse(file), item.Sequence, item.Partition);
    }

    /// <summary>Indexes physical positions or equality keys before yielding any data.</summary>
    /// <param name="scan">Current scan state.</param>
    /// <param name="file">Manifest file record.</param>
    /// <param name="item">Delete descriptor.</param>
    /// <param name="resolver">Stream resolver.</param>
    /// <returns>Index completion.</returns>
    /// <exception cref="FormatException">The declared count disagrees with the file.</exception>
    private static async Task IndexDeletesAsync(
        ScanContext scan,
        IReadOnlyDictionary<string, object?> file,
        ScanFile item,
        Func<string, CancellationToken, ValueTask<Stream>> resolver)
    {
        var (index, equality, token) = scan;
        var writer = ManifestInteger(file, ContentField) == EqualityDeletes ? PrepareEquality(equality, item, file) : null;
        await using var stream = await resolver(item.File.Path, token).ConfigureAwait(false);
        var remaining = item.File.RecordCount;
        await using var rows = DecodeRows(item.File.Format, stream, token).GetAsyncEnumerator(token);
        while (await rows.MoveNextAsync().ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            var row = rows.Current;
            if (remaining == 0)
            {
                throw new FormatException("Unexpected additional Iceberg delete record.");
            }

            remaining--;
            if (writer is null)
            {
                index!.Add(ManifestText(row, "file_path"), ManifestInteger(row, "pos"), item.Sequence, item.Partition);
            }
            else
            {
                writer.Add(row);
            }
        }

        if (remaining != 0)
        {
            throw new FormatException("Missing Iceberg delete records.");
        }
    }

    /// <summary>Decodes either kind of physical file using the declared format.</summary>
    /// <param name="format">Format from the manifest.</param>
    /// <param name="stream">Physical file.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>Physical rows in source order.</returns>
    private static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> DecodeRows(IcebergFileFormat format, Stream stream, CancellationToken token) =>
        format switch
        {
            IcebergFileFormat.Avro => AvroFile.ReadLogicalAsync(stream, token),
            IcebergFileFormat.Orc => OrcFile.ReadAsync(stream, token),
            _ => Parquet.ReadAsync(stream, token),
        };

    /// <summary>State shared by the parent iterator and manifest traversal.</summary>
    /// <param name="Index">Delete index, or null for descriptor-only traversal.</param>
    /// <param name="Equality">Optional equality delete index.</param>
    /// <param name="Token">Combined execution and enumeration cancellation.</param>
    private readonly record struct ScanContext(IcebergPositionIndex? Index, IcebergEqualityIndex? Equality, CancellationToken Token);

    /// <summary>Manifest metadata required to resolve live entries.</summary>
    /// <param name="Path">Resolver path.</param>
    /// <param name="Deletes">Whether this manifest describes deletes.</param>
    /// <param name="Sequence">Inherited data sequence.</param>
    /// <param name="Spec">Partition specification identifier.</param>
    private readonly record struct ScanManifest(string Path, bool Deletes, long Sequence, long Spec);

    /// <summary>File metadata required to apply position deletes.</summary>
    /// <param name="File">Live descriptor.</param>
    /// <param name="Sequence">Data sequence.</param>
    /// <param name="Partition">Partition identity.</param>
    private readonly record struct ScanFile(IcebergDataFile File, long Sequence, IcebergPartition Partition);
}
