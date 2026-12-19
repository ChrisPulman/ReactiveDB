// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB;

/// <summary>Immutable spatial service captured from one database at statement binding.</summary>
internal sealed class SqlStatementBindings
{
    /// <summary>Unspellable SQL identifier carrying the activated spatial capability after wildcard expansion.</summary>
    private const string Spatial = "\0spatial";

    /// <summary>Whether spatial exports were captured.</summary>
    private readonly bool _spatial;

    /// <summary>Captured application exports.</summary>
    private readonly ImmutableDictionary<string, BoundScalarFunction> _functions;

    /// <summary>Initializes a new instance of the <see cref="SqlStatementBindings"/> class.</summary>
    internal SqlStatementBindings()
        : this(true, ImmutableDictionary.Create<string, BoundScalarFunction>(StringComparer.OrdinalIgnoreCase))
    {
    }

    /// <summary>Initializes a new instance of the <see cref="SqlStatementBindings"/> class.</summary>
    /// <param name="spatial">Spatial visibility.</param>
    /// <param name="functions">Immutable application exports.</param>
    internal SqlStatementBindings(bool spatial, ImmutableDictionary<string, BoundScalarFunction> functions)
    {
        _spatial = spatial;
        _functions = functions;
    }

    /// <summary>Combines services from one atomic activation publication.</summary>
    /// <param name="services">Captured services.</param>
    /// <returns>A merged service or null before activation.</returns>
    internal static SqlStatementBindings? Combine(IEnumerable<SqlStatementBindings> services)
    {
        SqlStatementBindings? combined = null;
        foreach (var service in services)
        {
            combined = combined is null ? service : new(combined._spatial || service._spatial, combined._functions.AddRange(service._functions));
        }

        return combined;
    }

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
    /// <exception cref="FormatException">An application function has invalid arity.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args, Dictionary<string, Func<T, object?>> columns)
    {
        var service = Capture(columns);
        if (service is null)
        {
            return null;
        }

        if (service._functions.TryGetValue(name, out var function))
        {
            if (args.Count != 1)
            {
                throw new FormatException("Application scalar functions require one argument.");
            }

            return row => function.Invoke([args[0](row)], CancellationToken.None);
        }

        return service._spatial ? BindSpatial(name, args) : null;
    }

    /// <summary>Registers the captured capability in a private scalar binding scope.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="columns">Private expression accessors.</param>
    internal void Map<T>(Dictionary<string, Func<T, object?>> columns) => columns[Spatial] = Read<T>;

    /// <summary>Binds a statically rooted spatial export.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="name">SQL function name.</param>
    /// <param name="args">Argument readers.</param>
    /// <returns>A spatial reader or null for another function.</returns>
    private static Func<T, object?>? BindSpatial<T>(string name, List<Func<T, object?>> args) =>
        SqlSpatial.Bind(name, args)
            ?? SqlSpatialBinary.Bind(name, args)
            ?? SqlSpatialGeoJson.Bind(name, args)
            ?? SqlSpatialMeasurements.Bind(name, args)
            ?? BindGeometryOperations(name, args)
            ?? SqlSpatialPredicates.Bind(name, args)
            ?? SqlSpheroidFunctions.Bind(name, args)
            ?? (name == "ST_TRANSFORM" ? SqlSpatialTransform.Bind(name, args) : null);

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
