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
    private const string Contract = ApplicationExtension.Contract;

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

    /// <summary>Adds application descriptors to the built-in catalog.</summary>
    /// <param name="descriptors">Application registrations.</param>
    /// <returns>A validated registry.</returns>
    internal static StaticExtensionRegistry<object, SqlStatementBindings> CreateRegistry(IEnumerable<StaticExtensionDescriptor<object, SqlStatementBindings>> descriptors) =>
        new([.. Registry.CreatePlan(Contract), .. descriptors]);

    /// <summary>Creates one lifecycle without activating its services.</summary>
    /// <returns>A fresh database extension scope.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static DatabaseExtensions Create() => Create(Registry, null, null, null);

    /// <summary>Combines a manifest with the reserved built-in catalog.</summary>
    /// <param name="manifest">Application registrations and host policy.</param>
    /// <param name="catalog">Reads the latest committed catalog of the database.</param>
    /// <returns>An independent lifecycle under the host policy.</returns>
    internal static DatabaseExtensions Create(ApplicationExtensionManifest manifest, Func<DatabaseSnapshot> catalog)
    {
        var restricted = ImmutableDictionary.CreateBuilder<string, string>(StringComparer.OrdinalIgnoreCase);
        if (manifest.Policy is { AllowExperimental: false })
        {
            foreach (var descriptor in manifest.Descriptors)
            {
                if (descriptor.Application is { ExperimentalCapability: { } capability })
                {
                    restricted.AddRange(descriptor.Exports.Select(export => KeyValuePair.Create(export, capability)));
                }
            }
        }

        return Create(
            CreateRegistry(manifest.Descriptors),
            manifest.Policy,
            catalog,
            restricted.Count == 0 ? null : SqlStatementBindings.ForRestricted(restricted.ToImmutable()));
    }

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

        return Create(new(descriptors), null, null, null);
    }

    /// <summary>Creates a lifecycle whose activations run under a host policy.</summary>
    /// <param name="registry">Validated registrations.</param>
    /// <param name="policy">Host policy, or null for a host that sets none.</param>
    /// <param name="catalog">Reads the latest committed catalog.</param>
    /// <param name="baseline">Bindings that apply before any activation.</param>
    /// <returns>An independent lifecycle.</returns>
    private static DatabaseExtensions Create(
        StaticExtensionRegistry<object, SqlStatementBindings> registry,
        ExtensionHostPolicy? policy,
        Func<DatabaseSnapshot>? catalog,
        SqlStatementBindings? baseline) =>
        new(new(registry, Contract, new ExtensionActivation(policy ?? ExtensionHostPolicy.CreateDefault(), catalog).ActivateAsync, ExtensionActivation.ReleaseAsync), baseline);
}
