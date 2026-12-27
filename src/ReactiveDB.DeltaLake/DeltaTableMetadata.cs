// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Schema information required to read a snapshot.</summary>
/// <param name="Partitions">Partition names and primitive types.</param>
/// <param name="Mapping">Optional logical column mapping.</param>
/// <param name="Schema">Schema text of a table without column mapping, when present.</param>
internal sealed record DeltaTableMetadata(Dictionary<string, string> Partitions, DeltaColumnMapping? Mapping, string? Schema = null)
{
    /// <summary>Prefix of properties interpreted by table readers and writers.</summary>
    private const string PropertyPrefix = "delta.";

    /// <summary>Property that selects how columns are found.</summary>
    private const string MappingMode = "delta.columnMapping.mode";

    /// <summary>Properties that cannot change the rows of an existing snapshot.</summary>
    private static readonly FrozenSet<string> NeutralProperties = new[]
    {
        MappingMode,
        "delta.appendOnly",
        "delta.checkpoint.writeStatsAsJson",
        "delta.checkpoint.writeStatsAsStruct",
        "delta.checkpointInterval",
        "delta.checkpointPolicy",
        "delta.checkpointRetentionDuration",
        "delta.columnMapping.maxColumnId",
        "delta.compatibility.symlinkFormatManifest.enabled",
        "delta.dataSkippingNumIndexedCols",
        "delta.dataSkippingStatsColumns",
        "delta.deletedFileRetentionDuration",
        "delta.enableChangeDataFeed",
        "delta.enableDeletionVectors",
        "delta.enableExpiredLogCleanup",
        "delta.enableIcebergCompatV1",
        "delta.enableIcebergCompatV2",
        "delta.enableInCommitTimestamps",
        "delta.enableRowTracking",
        "delta.inCommitTimestampEnablementTimestamp",
        "delta.inCommitTimestampEnablementVersion",
        "delta.isolationLevel",
        "delta.logRetentionDuration",
        "delta.minReaderVersion",
        "delta.minWriterVersion",
        "delta.parquet.compression.codec",
        "delta.randomizeFilePrefixes",
        "delta.randomPrefixLength",
        "delta.rowTracking.materializedRowCommitVersionColumnName",
        "delta.rowTracking.materializedRowIdColumnName",
        "delta.setTransactionRetentionDuration",
        "delta.targetFileSize",
        "delta.tuneFileSizesForRewrites",
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>Validates table metadata and reads its schema.</summary>
    /// <param name="value">Metadata action.</param>
    /// <returns>The reader schema.</returns>
    /// <exception cref="FormatException">The metadata is malformed.</exception>
    /// <exception cref="NotSupportedException">Table properties or types are unsupported.</exception>
    internal static DeltaTableMetadata Parse(JsonElement value)
    {
        if (value.GetProperty("format").GetProperty("provider").GetString() != "parquet")
        {
            throw new NotSupportedException("Only Parquet Delta tables are supported.");
        }

        var mode = ReadMode(value);
        var partitions = DeltaPartitionSchema.Parse(value);
        if (mode is "none")
        {
            return new(partitions, null, value.TryGetProperty("schemaString", out var text) && text.ValueKind == JsonValueKind.String ? text.GetString() : null);
        }

        if (mode is not ("name" or "id"))
        {
            throw new NotSupportedException($"The Delta column mapping mode '{mode}' is unsupported.");
        }

        using var schema = DeltaPartitionSchema.ReadSchema(value);
        return new(partitions, new(DeltaPartitionSchema.GetFields(schema.RootElement), partitions, mode is "id"));
    }

    /// <summary>Finds the columns that every row has, including those added after its file was written.</summary>
    /// <returns>Data columns in schema order, or null when a mapping or no schema applies.</returns>
    internal DeltaColumn[]? ReadColumns()
    {
        if (Schema is null)
        {
            return null;
        }

        using var document = JsonDocument.Parse(Schema);
        return DeltaColumnMapping.Unmapped(DeltaPartitionSchema.GetFields(document.RootElement), Partitions);
    }

    /// <summary>Rejects properties that could change how rows are read.</summary>
    /// <param name="metadata">Metadata action.</param>
    /// <returns>The column mapping mode.</returns>
    /// <exception cref="NotSupportedException">A table property is unknown.</exception>
    private static string ReadMode(JsonElement metadata)
    {
        var mode = "none";
        if (!metadata.TryGetProperty("configuration", out var configuration))
        {
            return mode;
        }

        foreach (var property in configuration.EnumerateObject())
        {
            if (property.Name.StartsWith(PropertyPrefix, StringComparison.Ordinal) && !NeutralProperties.Contains(property.Name))
            {
                throw new NotSupportedException($"The Delta table property '{property.Name}' is unsupported.");
            }

            if (property.NameEquals(MappingMode))
            {
                mode = DeltaPartitionSchema.ReadString(property.Value);
            }
        }

        return mode;
    }
}
