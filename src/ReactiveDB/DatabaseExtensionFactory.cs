// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Roots the built-in spatial and locale capabilities in an independent database scope.</summary>
internal static class DatabaseExtensionFactory
{
    /// <summary>Current statically compiled engine and extension contract.</summary>
    private const string Contract = "1.0.0";

    /// <summary>Immutable registration metadata shared without sharing activation state.</summary>
    private static readonly StaticExtensionRegistry<object, SqlStatementBindings> Registry = new(
        [new(
            "spatial",
            Contract,
            (Contract, Contract),
            [],
            [
                "ST_Point(double,double)",
                "ST_GeomFromText(varchar)",
                "ST_AsText(geometry)",
                "ST_X(geometry)",
                "ST_Y(geometry)",
                "ST_GeometryType(geometry)",
                "ST_IsEmpty(geometry)",
                "ST_AsWKB(geometry)",
                "ST_AsBinary(geometry)",
                "ST_GeomFromWKB(blob)",
                "ST_AsGeoJSON(geometry)",
                "ST_GeomFromGeoJSON(varchar)",
                "ST_Area(geometry)",
                "ST_Perimeter(geometry)",
                "ST_Length(geometry)",
                "ST_Envelope(geometry)",
                "ST_XMin(geometry)",
                "ST_XMax(geometry)",
                "ST_YMin(geometry)",
                "ST_YMax(geometry)",
                "ST_Centroid(geometry)",
                "ST_FlipCoordinates(geometry)",
                "ST_Reverse(geometry)",
                "ST_LineInterpolatePoint(geometry,double)",
                "ST_LineSubstring(geometry,double,double)",
                "ST_LineLocatePoint(geometry,geometry)",
                "ST_PointN(geometry,integer)",
                "ST_StartPoint(geometry)",
                "ST_EndPoint(geometry)",
                "ST_NPoints(geometry)",
                "ST_NumPoints(geometry)",
                "ST_Contains(geometry,geometry)",
                "ST_Intersects(geometry,geometry)",
                "ST_Within(geometry,geometry)",
                "ST_Transform(geometry,varchar,varchar)",
                "ST_Transform(geometry,varchar,varchar,boolean)",
                "ST_Distance_Spheroid(geometry,geometry)",
                "ST_Distance_Spheroid(geometry,geometry,varchar)",
                "ST_DWithin_Spheroid(geometry,geometry,double)",
                "ST_DWithin_Spheroid(geometry,geometry,double,varchar)",
            ],
            ([], [], ["spatial"]),
            static _ => new()),
        new(
            "icu",
            Contract,
            (Contract, Contract),
            [],
            [],
            ([], [], ["icu"]),
            static _ => new(false, ImmutableDictionary.Create<string, BoundScalarFunction>(StringComparer.OrdinalIgnoreCase)))]);

    /// <summary>Creates one lifecycle without activating its services.</summary>
    /// <returns>A fresh database extension scope.</returns>
    internal static DatabaseExtensions Create() => new(new(
        Registry,
        Contract,
        static (entry, _) => ValueTask.FromResult(entry.Factory(entry)),
        static _ => ValueTask.CompletedTask));

    /// <summary>Combines application bundles with the reserved built-in catalog.</summary>
    /// <param name="extensions">Application-selected bundles.</param>
    /// <returns>An independent lifecycle and immutable dispatch catalog.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static DatabaseExtensions Create(IEnumerable<ApplicationScalarExtension> extensions) => Create(extensions, []);

    /// <summary>Combines application scalar and table bundles with the built-in catalog.</summary>
    /// <param name="extensions">Application-selected scalar bundles.</param>
    /// <param name="tables">Application-selected table bundles.</param>
    /// <returns>An independent lifecycle and immutable dispatch catalog.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static DatabaseExtensions Create(IEnumerable<ApplicationScalarExtension> extensions, IEnumerable<ApplicationTableExtension> tables) => Create(extensions, tables, []);

    /// <summary>Combines application functions with the built-in catalog.</summary>
    /// <param name="extensions">Application-selected scalar bundles.</param>
    /// <param name="tables">Application-selected table bundles.</param>
    /// <param name="aggregates">Application-selected aggregate bundles.</param>
    /// <returns>An independent lifecycle and immutable dispatch catalog.</returns>
    internal static DatabaseExtensions Create(IEnumerable<ApplicationScalarExtension> extensions, IEnumerable<ApplicationTableExtension> tables, IEnumerable<ApplicationAggregateExtension> aggregates)
    {
        ArgumentNullException.ThrowIfNull(extensions);
        ArgumentNullException.ThrowIfNull(tables);
        ArgumentNullException.ThrowIfNull(aggregates);
        var descriptors = Registry.CreatePlan(Contract).ToBuilder();
        foreach (var extension in extensions)
        {
            ArgumentNullException.ThrowIfNull(extension);
            descriptors.Add(extension.Descriptor);
        }

        foreach (var table in tables)
        {
            ArgumentNullException.ThrowIfNull(table);
            descriptors.Add(table.Descriptor);
        }

        foreach (var aggregate in aggregates)
        {
            ArgumentNullException.ThrowIfNull(aggregate);
            descriptors.Add(aggregate.Descriptor);
        }

        return new(new(new(descriptors), Contract, static (entry, _) => ValueTask.FromResult(entry.Factory(entry)), static _ => ValueTask.CompletedTask));
    }
}
