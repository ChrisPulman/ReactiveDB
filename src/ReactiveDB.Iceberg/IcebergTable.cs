// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB;

/// <summary>Reads Iceberg metadata without opening implicit filesystem or network resources.</summary>
public static partial class IcebergTable
{
    /// <summary>Latest supported metadata version.</summary>
    private const int MaximumFormatVersion = 3;

    /// <summary>First version with deletion vectors, row lineage and default values.</summary>
    private const int LineageFormatVersion = 3;

    /// <summary>Selects a current or explicit snapshot from version 1, 2 or 3 metadata.</summary>
    /// <param name="metadata">Caller-owned metadata JSON stream.</param>
    /// <param name="snapshotId">Explicit snapshot identifier, or null for current.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>The selected snapshot, or null for an empty table.</returns>
    /// <exception cref="NotSupportedException">The metadata version is unsupported.</exception>
    /// <exception cref="FormatException">Metadata is inconsistent or a snapshot is missing.</exception>
    public static async Task<IcebergSnapshot?> ReadSnapshotAsync(Stream metadata, long? snapshotId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        using var document = await JsonDocument.ParseAsync(metadata, cancellationToken: cancellationToken).ConfigureAwait(false);
        var root = ValidateMetadata(document);
        var selected = snapshotId ?? OptionalInteger(root, "current-snapshot-id");
        return selected is null or -1 ? null : FindSnapshot(root, selected.Value, snapshotId is null, cancellationToken);
    }

    /// <summary>Resolves a branch or tag by its exact name, including the implicit main branch.</summary>
    /// <param name="metadata">Caller-owned metadata JSON stream.</param>
    /// <param name="name">Case-sensitive reference name.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>The referenced snapshot, or null for an empty main branch.</returns>
    /// <exception cref="FormatException">The reference is missing, ambiguous or inconsistent.</exception>
    public static async Task<IcebergSnapshot?> ReadReferenceAsync(Stream metadata, string name, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        ArgumentException.ThrowIfNullOrEmpty(name);
        using var document = await JsonDocument.ParseAsync(metadata, cancellationToken: cancellationToken).ConfigureAwait(false);
        var root = ValidateMetadata(document);
        var selected = SelectReference(root, name, out var isBranch, cancellationToken);
        return selected.HasValue ? FindSnapshot(root, selected.Value, isBranch, cancellationToken) : null;
    }

    /// <summary>Finds the last recorded main snapshot at or before an instant, including rollbacks.</summary>
    /// <param name="metadata">Caller-owned metadata JSON stream.</param>
    /// <param name="instant">Inclusive instant at millisecond precision.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>The selected snapshot, or null when no retained log entry qualifies.</returns>
    /// <exception cref="FormatException">The log is malformed or the requested snapshot is unavailable.</exception>
    public static async Task<IcebergSnapshot?> ReadSnapshotAtAsync(Stream metadata, DateTimeOffset instant, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        using var document = await JsonDocument.ParseAsync(metadata, cancellationToken: cancellationToken).ConfigureAwait(false);
        var root = ValidateMetadata(document);
        var selected = SelectAt(root, instant.ToUnixTimeMilliseconds(), cancellationToken);
        return selected.HasValue ? FindSnapshot(root, selected.Value, false, cancellationToken) : null;
    }

    /// <summary>Reads a required integer.</summary>
    /// <param name="value">Object.</param>
    /// <param name="name">Property.</param>
    /// <returns>Integer.</returns>
    /// <exception cref="FormatException">The property is missing or invalid.</exception>
    internal static long RequiredInteger(JsonElement value, string name) =>
        OptionalInteger(value, name) ?? throw new FormatException($"Missing Iceberg integer '{name}'.");

    /// <summary>Reads an optional integer.</summary>
    /// <param name="value">Object.</param>
    /// <param name="name">Property.</param>
    /// <returns>Integer or null.</returns>
    /// <exception cref="FormatException">The property is invalid.</exception>
    internal static long? OptionalInteger(JsonElement value, string name)
    {
        if (value.ValueKind != JsonValueKind.Object)
        {
            throw new FormatException("Expected an Iceberg metadata object.");
        }

        if (!value.TryGetProperty(name, out var property) || property.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        return property.ValueKind == JsonValueKind.Number && property.TryGetInt64(out var number) ? number : throw new FormatException($"Invalid Iceberg integer '{name}'.");
    }

    /// <summary>Reads a required nonempty string.</summary>
    /// <param name="value">Object.</param>
    /// <param name="name">Property.</param>
    /// <returns>Text.</returns>
    /// <exception cref="FormatException">The property is missing or invalid.</exception>
    internal static string RequiredText(JsonElement value, string name)
    {
        if (value.ValueKind != JsonValueKind.Object || !value.TryGetProperty(name, out var property) || property.ValueKind != JsonValueKind.String || property.ValueEquals(string.Empty))
        {
            throw new FormatException($"Invalid Iceberg string '{name}'.");
        }

        return property.GetString()!;
    }

    /// <summary>Validates the metadata format before resolving any selection.</summary>
    /// <param name="document">Parsed metadata.</param>
    /// <returns>The validated root.</returns>
    /// <exception cref="NotSupportedException">The metadata version is unsupported.</exception>
    private static JsonElement ValidateMetadata(JsonDocument document)
    {
        var root = document.RootElement;
        var version = RequiredInteger(root, "format-version");
        if (version is < 1 or > MaximumFormatVersion)
        {
            throw new NotSupportedException($"Iceberg format version {version} is unsupported. The supported versions are 1, 2 and 3.");
        }

        return root;
    }

    /// <summary>Finds a unique requested snapshot.</summary>
    /// <param name="root">Metadata root.</param>
    /// <param name="identifier">Requested identifier.</param>
    /// <param name="useCurrentSchema">Whether version 3 rows use the current table schema instead of the snapshot schema.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>The selected snapshot.</returns>
    /// <exception cref="FormatException">The snapshot is absent or ambiguous.</exception>
    private static IcebergSnapshot FindSnapshot(JsonElement root, long identifier, bool useCurrentSchema, CancellationToken cancellationToken)
    {
        if (!root.TryGetProperty("snapshots", out var snapshots) || snapshots.ValueKind != JsonValueKind.Array)
        {
            throw new FormatException("Iceberg snapshots must be an array.");
        }

        IcebergSnapshot? result = null;
        foreach (var snapshot in snapshots.EnumerateArray())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (RequiredInteger(snapshot, "snapshot-id") != identifier)
            {
                continue;
            }

            if (result is not null)
            {
                throw new FormatException("Duplicate Iceberg snapshot identifier.");
            }

            result = ReadSnapshot(root, snapshot, identifier, useCurrentSchema);
        }

        return result ?? throw new FormatException("Requested Iceberg snapshot was not found.");
    }

    /// <summary>Reads one snapshot with the metadata that its rows need.</summary>
    /// <param name="root">Metadata root.</param>
    /// <param name="snapshot">Selected snapshot.</param>
    /// <param name="identifier">Snapshot identifier.</param>
    /// <param name="useCurrentSchema">Whether version 3 rows use the current table schema.</param>
    /// <returns>The snapshot.</returns>
    private static IcebergSnapshot ReadSnapshot(JsonElement root, JsonElement snapshot, long identifier, bool useCurrentSchema)
    {
        var schema = OptionalInteger(snapshot, "schema-id");
        return new(identifier, RequiredText(snapshot, "manifest-list"), schema.HasValue ? checked((int)schema.Value) : null)
        {
            Layout = RequiredInteger(root, "format-version") < LineageFormatVersion ? null : IcebergLayout.Parse(root, snapshot, useCurrentSchema),
            Location = root.TryGetProperty("location", out var location) && location.ValueKind == JsonValueKind.String ? location.GetString() : null,
        };
    }
}
