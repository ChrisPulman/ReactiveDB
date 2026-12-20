// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB;

/// <summary>Reads Iceberg metadata without opening implicit filesystem or network resources.</summary>
public static partial class IcebergTable
{
    /// <summary>Latest supported metadata version.</summary>
    private const int MaximumFormatVersion = 2;

    /// <summary>Selects a current or explicit snapshot from version 1 or 2 metadata.</summary>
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
        var root = document.RootElement;
        var version = RequiredInteger(root, "format-version");
        if (version is < 1 or > MaximumFormatVersion)
        {
            throw new NotSupportedException("Only Iceberg format versions 1 and 2 are supported.");
        }

        var selected = snapshotId ?? OptionalInteger(root, "current-snapshot-id");
        return selected is null or -1 ? null : FindSnapshot(root, selected.Value, cancellationToken);
    }

    /// <summary>Finds a unique requested snapshot.</summary>
    /// <param name="root">Metadata root.</param>
    /// <param name="identifier">Requested identifier.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>The selected snapshot.</returns>
    /// <exception cref="FormatException">The snapshot is absent or ambiguous.</exception>
    private static IcebergSnapshot FindSnapshot(JsonElement root, long identifier, CancellationToken cancellationToken)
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

            var schema = OptionalInteger(snapshot, "schema-id");
            result = new(identifier, RequiredText(snapshot, "manifest-list"), schema.HasValue ? checked((int)schema.Value) : null);
        }

        return result ?? throw new FormatException("Requested Iceberg snapshot was not found.");
    }

    /// <summary>Reads a required integer.</summary>
    /// <param name="value">Object.</param>
    /// <param name="name">Property.</param>
    /// <returns>Integer.</returns>
    /// <exception cref="FormatException">The property is missing or invalid.</exception>
    private static long RequiredInteger(JsonElement value, string name) =>
        OptionalInteger(value, name) ?? throw new FormatException($"Missing Iceberg integer '{name}'.");

    /// <summary>Reads an optional integer.</summary>
    /// <param name="value">Object.</param>
    /// <param name="name">Property.</param>
    /// <returns>Integer or null.</returns>
    /// <exception cref="FormatException">The property is invalid.</exception>
    private static long? OptionalInteger(JsonElement value, string name)
    {
        if (!value.TryGetProperty(name, out var property) || property.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        return property.TryGetInt64(out var number) ? number : throw new FormatException($"Invalid Iceberg integer '{name}'.");
    }

    /// <summary>Reads a required nonempty string.</summary>
    /// <param name="value">Object.</param>
    /// <param name="name">Property.</param>
    /// <returns>Text.</returns>
    /// <exception cref="FormatException">The property is missing or invalid.</exception>
    private static string RequiredText(JsonElement value, string name)
    {
        if (!value.TryGetProperty(name, out var property) || property.ValueKind != JsonValueKind.String || string.IsNullOrEmpty(property.GetString()))
        {
            throw new FormatException($"Invalid Iceberg string '{name}'.");
        }

        return property.GetString()!;
    }
}
