// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Declares a spatial, vector or collated index. Only this declaration is stored.</summary>
/// <param name="Name">Stored index name.</param>
/// <param name="Method">Access method.</param>
/// <param name="Column">Indexed column.</param>
/// <param name="Version">Version of the structure or locale data that built the index.</param>
/// <param name="Collation">Comparison policy of a collated index.</param>
/// <param name="Vector">Parameters of a vector index.</param>
internal sealed record SqlMethodDefinition(string Name, string Method, string Column, string Version, SqlCollation? Collation = null, SqlVectorOptions? Vector = null)
{
    /// <summary>Spatial method name.</summary>
    internal const string Spatial = "RTREE";

    /// <summary>Vector method name.</summary>
    internal const string Neighbor = "HNSW";

    /// <summary>Collated method name.</summary>
    internal const string Collated = "COLLATED";

    /// <summary>Version of the envelope hierarchy.</summary>
    private const string SpatialVersion = "1";

    /// <summary>Version of the proximity graph.</summary>
    private const string NeighborVersion = "1";

    /// <summary>Gets the version that this engine builds.</summary>
    internal string EngineVersion => Method switch
    {
        Spatial => SpatialVersion,
        Neighbor => NeighborVersion,
        _ => Collation!.DataVersion,
    };

    /// <summary>Gets a value indicating whether another structure or data version built the index.</summary>
    internal bool Stale => Version != EngineVersion;

    /// <summary>Gets the indexed expression in stored spelling.</summary>
    internal string Expression => Collation is null ? Column : $"{Column} COLLATE {Collation.Name}";

    /// <summary>Replaces the version with the one that this engine builds.</summary>
    /// <returns>A current declaration.</returns>
    internal SqlMethodDefinition Renew() => this with { Version = EngineVersion };

    /// <summary>Writes the statement that creates the same index.</summary>
    /// <param name="index">Index spelling.</param>
    /// <param name="table">Table spelling.</param>
    /// <param name="expression">Column spelling.</param>
    /// <returns>SQL statement.</returns>
    internal string Statement(string index, string table, string expression)
    {
        var method = Collation is null ? $" USING {Method}" : string.Empty;
        var options = Vector is null ? string.Empty : $" WITH ({Vector.Describe()})";
        return $"CREATE INDEX {index} ON {table}{method} ({expression}){options}";
    }
}
