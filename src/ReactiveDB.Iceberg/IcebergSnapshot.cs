// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>An immutable selected Iceberg snapshot.</summary>
/// <param name="SnapshotId">Snapshot identifier.</param>
/// <param name="ManifestList">Resolver key for the manifest list.</param>
/// <param name="SchemaId">Optional schema identifier.</param>
[System.Diagnostics.DebuggerDisplay("Snapshot {SnapshotId}")]
public sealed record IcebergSnapshot(long SnapshotId, string ManifestList, int? SchemaId)
{
    /// <summary>Gets the version 3 schema and lineage, or null for older format versions and manually created snapshots.</summary>
    internal IcebergLayout? Layout { get; init; }

    /// <summary>Gets the table location in the metadata, used only to find files of a moved table.</summary>
    internal string? Location { get; init; }

    /// <inheritdoc/>
    public bool Equals(IcebergSnapshot? other) => other is not null && (SnapshotId, ManifestList, SchemaId) == (other.SnapshotId, other.ManifestList, other.SchemaId);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(SnapshotId, ManifestList, SchemaId);
}
