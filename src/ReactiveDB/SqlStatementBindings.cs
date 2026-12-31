// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Immutable spatial service captured from one database at statement binding.</summary>
internal sealed partial class SqlStatementBindings
{
    /// <summary>Unspellable SQL identifier carrying the activated spatial capability after wildcard expansion.</summary>
    private const string Spatial = "\0spatial";

    /// <summary>Beginning of every spatial function name.</summary>
    private const string SpatialPrefix = "ST_";

    /// <summary>Beginning of every application function name.</summary>
    private const string ApplicationPrefix = "app_";

    /// <summary>Application calls outside quoted SQL text and identifiers.</summary>
    private static readonly Regex Calls = new(
        """'(?:[^']|'')*'|"(?:[^"]|"")*"|\b(?<function>app_[a-z0-9_]+)\s*\(""",
        RegexOptions.NonBacktracking | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Whether spatial exports were captured.</summary>
    private readonly bool _spatial;

    /// <summary>Captured application exports.</summary>
    private readonly ImmutableDictionary<string, BoundScalarFunction> _functions;

    /// <summary>Execution token attached only to a query-local copy of the registrations.</summary>
    private CancellationToken _token;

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

    /// <summary>Gets the statement snapshot and cancellation token for full-text lookups.</summary>
    private (Func<string, ISqlSource> Resolve, CancellationToken Token)? Search { get; init; }

    /// <summary>Captures a resolver without changing application or spatial registrations.</summary>
    /// <param name="current">Existing exports.</param>
    /// <param name="resolve">Statement snapshot resolver.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>Statement-local services.</returns>
    internal static SqlStatementBindings WithFullText(SqlStatementBindings? current, Func<string, ISqlSource> resolve, CancellationToken token) =>
        new(current?._spatial ?? false, current?._functions ?? ImmutableDictionary<string, BoundScalarFunction>.Empty)
        {
            Search = (resolve, token),
            Restricted = current?.Restricted ?? NoRestrictions,
            Aggregates = current?.Aggregates ?? ImmutableDictionary.Create<string, ApplicationAggregateFunction>(StringComparer.OrdinalIgnoreCase),
        };

    /// <summary>Combines services from one atomic activation publication.</summary>
    /// <param name="services">Captured services.</param>
    /// <returns>A merged service or null before activation.</returns>
    internal static SqlStatementBindings? Combine(IEnumerable<SqlStatementBindings> services)
    {
        SqlStatementBindings? combined = null;
        foreach (var service in services)
        {
            combined = combined is null ? service : Merge(combined, service);
        }

        return combined;
    }

    /// <summary>Resolves the declared policy for application functions in this scope.</summary>
    /// <typeparam name="T">Source row type.</typeparam>
    /// <param name="name">Function name.</param>
    /// <param name="columns">Bound expression scope.</param>
    /// <returns>Registered volatility, or null for a different function family.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static ScalarVolatility? Volatility<T>(string name, Dictionary<string, Func<T, object?>> columns) =>
        Capture(columns) is { } service
            ? service._functions.GetValueOrDefault(name)?.Volatility ?? service.Aggregates.GetValueOrDefault(name)?.Volatility
            : null;

    /// <summary>Authenticates the private capability without evaluating an arbitrary reader.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="columns">Private scalar scope.</param>
    /// <returns>The captured service or null for absent or forged metadata.</returns>
    internal static SqlStatementBindings? Capture<T>(Dictionary<string, Func<T, object?>> columns) =>
        columns.TryGetValue(Spatial, out var reader) ? reader.Target as SqlStatementBindings : null;

    /// <summary>Reports the missing extension for an unbound function in a reserved namespace.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="name">Normalized function name.</param>
    /// <param name="columns">Private binding scope.</param>
    /// <exception cref="FormatException">No active extension provides the function.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static void RequireExtension<T>(string name, Dictionary<string, Func<T, object?>> columns) =>
        SqlInterchangeRejection.RequireExtension(name, Capture(columns) is { _spatial: true });

    /// <summary>Binds functions against the services and full-text indexes visible to this statement.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="name">Normalized function name.</param>
    /// <param name="args">Bound argument readers.</param>
    /// <param name="columns">Private binding scope.</param>
    /// <returns>Bound reader or null when unavailable.</returns>
    /// <exception cref="FormatException">An application function has invalid arity.</exception>
    /// <exception cref="InvalidOperationException">The requested full-text index is missing.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args, Dictionary<string, Func<T, object?>> columns)
    {
        var service = Capture(columns);
        if (service is null)
        {
            return null;
        }

        const string prefix = "FTS_MAIN_";
        const string suffix = ".MATCH_BM25";
        if (service.Search is { } scope && name.StartsWith(prefix, StringComparison.Ordinal) && name.EndsWith(suffix, StringComparison.Ordinal))
        {
            const int required = 2;
            if (args.Count is not (required or SqlFtsSearch.OptionArity))
            {
                throw new FormatException("match_bm25 requires a document key and a search query.");
            }

            if (scope.Resolve(name[prefix.Length..^suffix.Length]) is not SqlTable { FullText: not null } table)
            {
                throw new InvalidOperationException("No full-text index exists for the specified table.");
            }

            var search = SqlFtsSearch.Create(table, args);
            return SqlDeclaredReader<T>.Bind(row => search.Match(args[0](row), args[1](row), scope.Token), "DOUBLE");
        }

        if (service._functions.TryGetValue(name, out var function))
        {
            return SqlApplicationScalar.Bind(function, args, service._token);
        }

        return service._spatial ? BindSpatial(name, args) : null;
    }

    /// <summary>Checks for registered calls still awaiting lateral binding after literal scans were captured.</summary>
    /// <param name="sql">Rewritten SQL.</param>
    /// <returns>Whether a table registration is still needed.</returns>
    internal bool CallsTable(string sql)
    {
        for (var match = Calls.Match(sql); match.Success; match = match.NextMatch())
        {
            if (Tables.ContainsKey(match.Groups["function"].Value))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Checks whether ordering must retain the generated projection.</summary>
    /// <param name="expression">Unbound projection expression.</param>
    /// <returns>Whether a registered volatile function is present.</returns>
    internal bool ContainsVolatileApplication(string expression)
    {
        for (var match = Calls.Match(expression); match.Success; match = match.NextMatch())
        {
            var name = match.Groups["function"].Value;
            if ((_functions.GetValueOrDefault(name)?.Volatility ?? Aggregates.GetValueOrDefault(name)?.Volatility) == ScalarVolatility.Volatile)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Captures a cancellable query without mutating the shared registration.</summary>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>The statement-local view of application functions.</returns>
    internal SqlStatementBindings ForStatement(CancellationToken token)
    {
        if ((_functions.IsEmpty && Aggregates.IsEmpty) || token == _token)
        {
            return this;
        }

        var statement = (SqlStatementBindings)MemberwiseClone();
        statement._token = token;
        return statement;
    }

    /// <summary>Keeps the services for a statement that may call them. Every other statement reads its tables directly, through their indexes.</summary>
    /// <param name="sql">Statement text after macros were expanded.</param>
    /// <returns>These services, or null when the statement calls none of them.</returns>
    /// <exception cref="ExtensionException">The statement calls a function of an experimental feature that the host disabled.</exception>
    internal SqlStatementBindings? For(string sql)
    {
        var application = HasApplication && sql.Contains(ApplicationPrefix, StringComparison.OrdinalIgnoreCase);
        if (application)
        {
            RequireEnabled(sql);
        }

        return Search is not null
        || application
        || (_spatial && sql.Contains(SpatialPrefix, StringComparison.OrdinalIgnoreCase))
            ? this
            : null;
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
    private static Func<T, object?>? BindSpatial<T>(string name, List<Func<T, object?>> args)
    {
        var read = SqlSpatial.Bind(name, args)
            ?? SqlSpatialBinary.Bind(name, args)
            ?? SqlSpatialGeoJson.Bind(name, args)
            ?? SqlSpatialMeasurements.Bind(name, args)
            ?? BindGeometryOperations(name, args)
            ?? SqlSpatialPredicates.Bind(name, args)
            ?? SqlSpheroidFunctions.Bind(name, args)
            ?? (name == "ST_TRANSFORM" ? SqlSpatialTransform.Bind(name, args) : null);
        return read is null ? null : SqlDeclaredReader<T>.Bind(read, SqlSpatialDeclaration.For(name));
    }

    /// <summary>Binds planar shape operations and vertex accessors.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="name">Normalized function name.</param>
    /// <param name="args">Bound argument readers.</param>
    /// <returns>The evaluator or null for another function family.</returns>
    private static Func<T, object?>? BindGeometryOperations<T>(string name, List<Func<T, object?>> args) =>
        SqlSpatialBounds.Bind(name, args)
        ?? SqlSpatialCentroid.Bind(name, args)
        ?? SqlSpatialFlip.Bind(name, args)
        ?? SqlSpatialRoutes.Bind(name, args)
        ?? SqlSpatialVertices.Bind(name, args);

    /// <summary>Supplies a private delegate identity bound to this immutable service.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="_">Unused row.</param>
    /// <returns>This captured service.</returns>
    private SqlStatementBindings Read<T>(T _) => this;
}
