// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Records = System.Collections.Immutable.ImmutableDictionary<object, ReactiveDB.SqlRecord>;

namespace ReactiveDB;

/// <summary>Packs the envelopes of one geometry column and remembers which geometry kinds it holds.</summary>
internal sealed class SqlSpatialHierarchy : ISqlMethodStructure
{
    /// <summary>Marks geometry whose bounds or kind cannot be used for pruning.</summary>
    internal const int Unsupported = 1 << 30;

    /// <summary>Bytes of one key, envelope and hierarchy level pair.</summary>
    private const int EntryBytes = 104;

    /// <summary>Initializes a new instance of the <see cref="SqlSpatialHierarchy"/> class.</summary>
    /// <param name="rows">Table rows.</param>
    /// <param name="position">Geometry column.</param>
    /// <param name="token">Cancellation token.</param>
    internal SqlSpatialHierarchy(Records rows, int position, CancellationToken token)
    {
        var entries = new List<KeyValuePair<object, SpatialEnvelope>>();
        foreach (var row in rows)
        {
            token.ThrowIfCancellationRequested();
            Kinds |= Inspect(row.Value.Values[position], out var envelope);
            if (envelope is { } bounds)
            {
                entries.Add(new(row.Key, bounds));
            }
        }

        Envelopes = new(entries, token);
    }

    /// <inheritdoc/>
    public long Count => Envelopes.Count;

    /// <inheritdoc/>
    public long EstimatedBytes => Count * EntryBytes;

    /// <summary>Gets the packed envelopes by row key.</summary>
    internal SpatialEnvelopeIndex<object> Envelopes { get; }

    /// <summary>Gets a bit for each stored geometry kind.</summary>
    internal int Kinds { get; }

    /// <summary>Reads the kind and bounds of one cell.</summary>
    /// <param name="value">Stored value.</param>
    /// <param name="envelope">Bounds, absent for null and empty geometry.</param>
    /// <returns>Bit of the geometry kind, or zero for null.</returns>
    internal static int Inspect(object? value, out SpatialEnvelope? envelope)
    {
        envelope = null;
        if (value is not ManagedGeometry geometry)
        {
            return 0;
        }

        try
        {
            var (minimumX, minimumY, maximumX, maximumY) = SqlSpatialBounds.Collect(geometry);
            envelope = double.IsPositiveInfinity(minimumX) ? null : new SpatialEnvelope(minimumX, minimumY, maximumX, maximumY);
            return 1 << (int)geometry.Kind;
        }
        catch (FormatException)
        {
            return Unsupported;
        }
    }
}
