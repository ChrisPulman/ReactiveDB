// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Immutable spatial service captured from one database at statement binding.</summary>
internal sealed class SqlStatementBindings
{
    /// <summary>Unspellable SQL identifier carrying the activated spatial capability after wildcard expansion.</summary>
    private const string Spatial = "\0spatial";

    /// <summary>Authenticates the private capability without evaluating an arbitrary reader.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="columns">Private scalar scope.</param>
    /// <returns>The captured service or null for absent or forged metadata.</returns>
    internal static SqlStatementBindings? Capture<T>(Dictionary<string, Func<T, object?>> columns) =>
        columns.TryGetValue(Spatial, out var reader) ? reader.Target as SqlStatementBindings : null;

    /// <summary>Binds spatial functions only when the statement captured their activated service.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="name">Normalized function name.</param>
    /// <param name="args">Bound argument readers.</param>
    /// <param name="columns">Private binding scope.</param>
    /// <returns>Spatial reader or null when unavailable.</returns>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args, Dictionary<string, Func<T, object?>> columns) =>
        Capture(columns) is null
            ? null
            : SqlSpatial.Bind(name, args)
            ?? SqlSpatialBinary.Bind(name, args)
            ?? SqlSpatialGeoJson.Bind(name, args)
            ?? SqlSpatialMeasurements.Bind(name, args)
            ?? BindGeometryOperations(name, args)
            ?? SqlSpatialPredicates.Bind(name, args)
            ?? SqlSpheroidFunctions.Bind(name, args)
            ?? (name == "ST_TRANSFORM" ? SqlSpatialTransform.Bind(name, args) : null);

    /// <summary>Registers the captured capability in a private scalar binding scope.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="columns">Private expression accessors.</param>
    internal void Map<T>(Dictionary<string, Func<T, object?>> columns) => columns[Spatial] = Read<T>;

    /// <summary>Binds planar shape operations and vertex accessors.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="name">Normalized function name.</param>
    /// <param name="args">Bound argument readers.</param>
    /// <returns>The evaluator or null for another function family.</returns>
    private static Func<T, object?>? BindGeometryOperations<T>(string name, List<Func<T, object?>> args) =>
        SqlSpatialBounds.Bind(name, args)
        ?? SqlSpatialCentroid.Bind(name, args)
        ?? SqlSpatialFlip.Bind(name, args)
        ?? SqlSpatialVertices.Bind(name, args);

    /// <summary>Supplies a private delegate identity bound to this immutable service.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="_">Unused row.</param>
    /// <returns>This captured service.</returns>
    private SqlStatementBindings Read<T>(T _) => this;
}
