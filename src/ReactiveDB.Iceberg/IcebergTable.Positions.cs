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

    /// <summary>Row identifier field of manifests and data files.</summary>
    private const string FirstRowField = "first_row_id";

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
        var (index, _, _, token) = scan;
        var isLineage = snapshot.Layout is not null;
        token.ThrowIfCancellationRequested();
        var data = new List<ScanManifest>();
        var deletes = new List<ScanManifest>();
        await using (var list = await resolver(snapshot.ManifestList, token).ConfigureAwait(false))
        {
            await foreach (var row in readRecords(list, token).WithCancellation(token).ConfigureAwait(false))
            {
                token.ThrowIfCancellationRequested();
                var manifest = ParseManifest(row, index is not null, isLineage);
                (manifest.Deletes ? deletes : data).Add(manifest);
            }
        }

        var paths = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < deletes.Count + data.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var manifest = i < deletes.Count ? deletes[i] : data[i - deletes.Count];
            var nextRowId = manifest.FirstRowId;
            await using var stream = await resolver(manifest.Path, token).ConfigureAwait(false);
            await foreach (var entry in readRecords(stream, token).WithCancellation(token).ConfigureAwait(false))
            {
                token.ThrowIfCancellationRequested();
                if (await PlanEntryAsync(scan, entry, manifest, paths, isLineage, resolver).ConfigureAwait(false) is { } item)
                {
                    yield return AssignRowId(item, ref nextRowId);
                }
            }
        }
    }

    /// <summary>Indexes a delete entry or describes a data file.</summary>
    /// <param name="scan">Current scan state.</param>
    /// <param name="entry">Manifest entry.</param>
    /// <param name="manifest">Parent manifest.</param>
    /// <param name="paths">Live file identities.</param>
    /// <param name="isLineage">Whether the metadata has version 3 fields.</param>
    /// <param name="resolver">Stream resolver.</param>
    /// <returns>A live data file, or null for a removed or delete entry.</returns>
    private static async ValueTask<ScanFile?> PlanEntryAsync(
        ScanContext scan,
        IReadOnlyDictionary<string, object?> entry,
        ScanManifest manifest,
        HashSet<string> paths,
        bool isLineage,
        Func<string, CancellationToken, ValueTask<Stream>> resolver)
    {
        if (LiveFile(entry, manifest.Deletes) is not { } file)
        {
            return null;
        }

        if (isLineage)
        {
            RejectEncryption(file);
            if (manifest.Deletes && ManifestText(file, "file_format").Equals("PUFFIN", StringComparison.OrdinalIgnoreCase))
            {
                AddVector(scan.Vectors!, entry, file, manifest);
                return null;
            }
        }

        var item = PlanFile(entry, file, manifest, paths);
        if (!manifest.Deletes)
        {
            return item;
        }

        await IndexDeletesAsync(scan, file, item, resolver).ConfigureAwait(false);
        return null;
    }

    /// <summary>Validates the descriptor and selects the planning phase.</summary>
    /// <param name="row">Manifest list row.</param>
    /// <param name="allowDeletes">Whether the consumer can filter deleted positions.</param>
    /// <param name="isLineage">Whether the metadata has version 3 fields.</param>
    /// <returns>Manifest with inheritance metadata.</returns>
    /// <exception cref="NotSupportedException">Unsupported content.</exception>
    private static ScanManifest ParseManifest(IReadOnlyDictionary<string, object?> row, bool allowDeletes, bool isLineage)
    {
        const string spec = "partition_spec_id";
        var content = row.ContainsKey(ContentField) ? ManifestInteger(row, ContentField) : 0;
        if (content > 1 || (content == 1 && !allowDeletes))
        {
            throw new NotSupportedException("This Iceberg scan cannot apply the manifest content.");
        }

        var sequence = content == 1 || row.ContainsKey(SequenceField) ? ManifestInteger(row, SequenceField) : 0;
        var specId = row.ContainsKey(spec) ? ManifestInteger(row, spec) : 0;
        if (isLineage)
        {
            RejectEncryption(row);
        }

        return new(ManifestText(row, "manifest_path"), content == 1, sequence, specId, isLineage ? OptionalManifestInteger(row, FirstRowField) : null);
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

        var sequence = ReadSequence(entry, manifest);
        var values = ReadPartition(file);
        return new(descriptor, sequence, new(manifest.Spec, values), manifest.Spec, values, OptionalManifestInteger(file, FirstRowField));
    }

    /// <summary>Assigns the first row identifier of a data file by inheritance.</summary>
    /// <param name="item">Data file.</param>
    /// <param name="next">Next identifier for a file without its own identifier.</param>
    /// <returns>The data file with its identifier.</returns>
    private static ScanFile AssignRowId(in ScanFile item, ref long? next)
    {
        if (item.FirstRowId is not null)
        {
            return item;
        }

        var assigned = next;
        next = checked(next + item.File.RecordCount);
        return item with { FirstRowId = assigned };
    }

    /// <summary>Indexes one deletion vector by its data file.</summary>
    /// <param name="vectors">Vectors by data path.</param>
    /// <param name="entry">Manifest entry.</param>
    /// <param name="file">Manifest file record.</param>
    /// <param name="manifest">Parent manifest.</param>
    /// <exception cref="FormatException">The entry is malformed, or the data file already has a deletion vector.</exception>
    private static void AddVector(Dictionary<string, IcebergDeletionVector> vectors, IReadOnlyDictionary<string, object?> entry, IReadOnlyDictionary<string, object?> file, in ScanManifest manifest)
    {
        var vector = new IcebergDeletionVector(
            ManifestText(file, "file_path"),
            ManifestInteger(file, "file_size_in_bytes"),
            ManifestText(file, "referenced_data_file"),
            ManifestInteger(file, "content_offset"),
            ManifestInteger(file, "content_size_in_bytes"),
            ManifestInteger(file, "record_count"),
            ReadSequence(entry, manifest),
            new(manifest.Spec, ReadPartition(file)));
        if (ManifestInteger(file, ContentField) != 1 || !vectors.TryAdd(vector.DataPath, vector))
        {
            throw new FormatException("An Iceberg data file can have only one deletion vector, which must be a position delete.");
        }
    }

    /// <summary>Finds the deletion vector of a data file.</summary>
    /// <param name="vectors">Vectors by data path.</param>
    /// <param name="item">Data file.</param>
    /// <returns>The vector, or null when every row is live.</returns>
    /// <exception cref="FormatException">The vector belongs to an older file or another partition.</exception>
    private static IcebergDeletionVector? FindVector(Dictionary<string, IcebergDeletionVector> vectors, in ScanFile item)
    {
        if (!vectors.TryGetValue(item.File.Path, out var vector))
        {
            return null;
        }

        return vector.Sequence >= item.Sequence && vector.Partition.Equals(item.Partition)
            ? vector
            : throw new FormatException("An Iceberg deletion vector is older than its data file or belongs to another partition.");
    }

    /// <summary>Rejects encrypted files before opening them.</summary>
    /// <param name="record">Manifest list or data file record.</param>
    /// <exception cref="NotSupportedException">The file is encrypted.</exception>
    private static void RejectEncryption(IReadOnlyDictionary<string, object?> record)
    {
        if (record.GetValueOrDefault("key_metadata") is not null)
        {
            throw new NotSupportedException("Encrypted Iceberg files with key_metadata are unsupported.");
        }
    }

    /// <summary>Reads an optional nonnegative manifest integer.</summary>
    /// <param name="record">Record.</param>
    /// <param name="name">Field.</param>
    /// <returns>The integer, or null when it is absent.</returns>
    private static long? OptionalManifestInteger(IReadOnlyDictionary<string, object?> record, string name) =>
        record.GetValueOrDefault(name) is null ? null : ManifestInteger(record, name);

    /// <summary>Reads the partition record of a file.</summary>
    /// <param name="file">Manifest file record.</param>
    /// <returns>Partition values, or null when absent.</returns>
    /// <exception cref="FormatException">The partition is not a record.</exception>
    private static IReadOnlyDictionary<string, object?>? ReadPartition(IReadOnlyDictionary<string, object?> file)
    {
        var partition = file.GetValueOrDefault("partition");
        if (partition is not null and not IReadOnlyDictionary<string, object?>)
        {
            throw new FormatException("Invalid Iceberg partition.");
        }

        return (IReadOnlyDictionary<string, object?>?)partition;
    }

    /// <summary>Resolves the data sequence number of an entry.</summary>
    /// <param name="entry">Manifest entry.</param>
    /// <param name="manifest">Parent manifest.</param>
    /// <returns>The stored or inherited sequence number.</returns>
    /// <exception cref="FormatException">An existing entry cannot inherit its sequence number.</exception>
    private static long ReadSequence(IReadOnlyDictionary<string, object?> entry, in ScanManifest manifest)
    {
        var sequence = manifest.Sequence;
        if (entry.GetValueOrDefault(SequenceField) is not null)
        {
            sequence = ManifestInteger(entry, SequenceField);
        }
        else if (sequence != 0 && ManifestInteger(entry, "status") != 1)
        {
            throw new FormatException("Only new Iceberg entries may inherit a nonzero data sequence.");
        }

        return sequence;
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
        var (index, equality, _, token) = scan;
        var writer = ManifestInteger(file, ContentField) == EqualityDeletes ? PrepareEquality(equality, item, file) : null;
        await using var stream = await resolver(item.File.Path, token).ConfigureAwait(false);
        var remaining = item.File.RecordCount;
        await using var rows = DecodeRows(item.File.Format, stream, false, token).GetAsyncEnumerator(token);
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
    /// <param name="isSql">Whether to replace the value types of the format with SQL values.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>Physical rows in source order.</returns>
    private static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> DecodeRows(IcebergFileFormat format, Stream stream, bool isSql, CancellationToken token) =>
        format switch
        {
            IcebergFileFormat.Avro when isSql => AvroFile.ReadSqlAsync(stream, token),
            IcebergFileFormat.Orc when isSql => OrcFile.ReadSqlAsync(stream, token),
            IcebergFileFormat.Avro => AvroFile.ReadLogicalAsync(stream, token),
            IcebergFileFormat.Orc => OrcFile.ReadAsync(stream, token),
            _ => Parquet.ReadAsync(stream, token),
        };

    /// <summary>State shared by the parent iterator and manifest traversal.</summary>
    /// <param name="Index">Delete index, or null for descriptor-only traversal.</param>
    /// <param name="Equality">Optional equality delete index.</param>
    /// <param name="Vectors">Deletion vectors by data path, or null for descriptor-only traversal.</param>
    /// <param name="Token">Combined execution and enumeration cancellation.</param>
    private readonly record struct ScanContext(IcebergPositionIndex? Index, IcebergEqualityIndex? Equality, Dictionary<string, IcebergDeletionVector>? Vectors, CancellationToken Token);

    /// <summary>Manifest metadata required to resolve live entries.</summary>
    /// <param name="Path">Resolver path.</param>
    /// <param name="Deletes">Whether this manifest describes deletes.</param>
    /// <param name="Sequence">Inherited data sequence.</param>
    /// <param name="Spec">Partition specification identifier.</param>
    /// <param name="FirstRowId">First inherited row identifier, or null.</param>
    private readonly record struct ScanManifest(string Path, bool Deletes, long Sequence, long Spec, long? FirstRowId);

    /// <summary>File metadata required to apply position deletes.</summary>
    /// <param name="File">Live descriptor.</param>
    /// <param name="Sequence">Data sequence.</param>
    /// <param name="Partition">Partition identity.</param>
    /// <param name="Specification">Partition specification identifier.</param>
    /// <param name="PartitionValues">Partition values by name.</param>
    /// <param name="FirstRowId">Identifier of the first row, or null.</param>
    private readonly record struct ScanFile(
        IcebergDataFile File,
        long Sequence,
        IcebergPartition Partition,
        long Specification,
        IReadOnlyDictionary<string, object?>? PartitionValues,
        long? FirstRowId);

    /// <summary>Deletes that apply to one data file.</summary>
    /// <param name="Equality">Applicable equality predicates.</param>
    /// <param name="Positions">Sequence numbers of deleted positions.</param>
    /// <param name="Deletions">Deletion vector, which replaces position delete files.</param>
    /// <param name="Sequence">Data sequence number of the file.</param>
    private readonly record struct RowFilter(List<IcebergEqualityIndex.Probe>? Equality, Dictionary<long, long>? Positions, RawDeletionCursor? Deletions, long Sequence)
    {
        /// <summary>Tests the next physical row.</summary>
        /// <param name="row">Physical row.</param>
        /// <param name="position">Zero-based position.</param>
        /// <returns>Whether the row is deleted.</returns>
        internal bool IsDeleted(IReadOnlyDictionary<string, object?> row, long position) =>
            Deletions?.Skip() == true
            || (Positions is not null && Positions.TryGetValue(position, out var sequence) && sequence >= Sequence)
            || IcebergEqualityIndex.Matches(Equality, row);
    }

    /// <summary>Converts the physical rows of one data file.</summary>
    /// <param name="projection">Selected schema, or null for a version 1 or 2 table.</param>
    /// <param name="options">Scan options.</param>
    /// <param name="item">Data file.</param>
    /// <param name="hasLineage">Whether the snapshot has row lineage.</param>
    private sealed class RowReader(IcebergProjection? projection, IcebergReadOptions options, ScanFile item, bool hasLineage)
    {
        /// <summary>Position of the next physical row.</summary>
        private long _position;

        /// <summary>Converts the next physical row.</summary>
        /// <param name="row">Physical row.</param>
        /// <param name="filter">Applicable deletes.</param>
        /// <returns>The visible row, or null when it is deleted.</returns>
        internal IReadOnlyDictionary<string, object?>? Read(IReadOnlyDictionary<string, object?> row, in RowFilter filter)
        {
            var position = _position++;
            if (filter.IsDeleted(row, position))
            {
                return null;
            }

            if (projection is null)
            {
                return row;
            }

            var record = projection.Read(row);
            if (options.IncludeRowId)
            {
                AddLineage(record, row, IcebergProjection.RowIdName, IcebergProjection.RowIdField, item.FirstRowId + position);
            }

            if (options.IncludeLastUpdatedSequenceNumber)
            {
                AddLineage(record, row, IcebergProjection.LastUpdatedName, IcebergProjection.LastUpdatedField, item.Sequence);
            }

            return record;
        }

        /// <summary>Checks the row count and the deleted positions after the last row.</summary>
        /// <param name="deletions">Optional deletion vector.</param>
        /// <exception cref="FormatException">The file or its deletes disagree with the manifest.</exception>
        internal void Complete(RawDeletionCursor? deletions)
        {
            deletions?.Complete();
            if (projection is not null && _position != item.File.RecordCount)
            {
                throw new FormatException("An Iceberg data file has another row count than its manifest declares.");
            }
        }

        /// <summary>Adds one row lineage column.</summary>
        /// <param name="record">Logical record.</param>
        /// <param name="row">Physical record.</param>
        /// <param name="name">Reserved column name.</param>
        /// <param name="field">Reserved field identifier.</param>
        /// <param name="inherited">Value for rows that do not store it.</param>
        /// <exception cref="FormatException">The table has a column with the reserved name.</exception>
        private void AddLineage(Dictionary<string, object?> record, IReadOnlyDictionary<string, object?> row, string name, int field, long? inherited)
        {
            if (!record.TryAdd(name, hasLineage ? projection!.ReadLineage(row, field, inherited) : null))
            {
                throw new FormatException($"The Iceberg table has a column with the reserved name '{name}'.");
            }
        }
    }
}
