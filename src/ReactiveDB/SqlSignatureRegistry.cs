// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Builds shared, read-only function parameter lists once per process.</summary>
internal sealed class SqlSignatureRegistry
{
    /// <summary>SQL signature metadata.</summary>
    private const string CatalogScalar = "scalar";

    /// <summary>First identifier reserved for extended signatures.</summary>
    private const int FirstIdentity = -10_000;

    /// <summary>Additional native overloads use a separate identity range.</summary>
    private readonly List<object?[]> _rows = [];

    /// <summary>Creates the native extension catalog in deterministic registration order.</summary>
    /// <returns>Additional catalog entries.</returns>
    internal static IEnumerable<object?[]> Create()
    {
        var registry = new SqlSignatureRegistry();
        SqlSignaturesMath.Register(registry);
        SqlSignaturesBits.Register(registry);
        SqlSignaturesLists.Register(registry);
        SqlSignaturesVectors.Register(registry);
        SqlSignaturesJson.Register(registry);
        SqlSignaturesTemporal.Register(registry);
        SqlSignaturesPatterns.Register(registry);
        SqlSignaturesText.Register(registry);
        SqlSignaturesMaps.Register(registry);
        SqlSignaturesStatistics.Register(registry);
        SqlSignaturesEncoding.Register(registry);
        SqlSignaturesIntervals.Register(registry);
        SqlSignaturesSimilarity.Register(registry);
        SqlSignaturesAggregates.Register(registry);
        SqlSignaturesSeries.Register(registry);
        SqlSignaturesUuid.Register(registry);
        registry.Add("json_array json_object", CatalogScalar, "JSON", [], "ANY");
        registry.Add("concat", CatalogScalar, "VARCHAR", ["value:ANY"], "ANY");
        registry.Add("concat_ws", CatalogScalar, "VARCHAR", ["separator:VARCHAR", "value:ANY"], "ANY");
        SqlSignaturesWindows.Register(registry);
        SqlSignaturesContext.Register(registry);
        SqlSignaturesMiscellaneous.Register(registry);
        SqlSignaturesReductions.Register(registry);
        SqlSignaturesSources.Register(registry);
        SqlSignaturesSpatial.Register(registry);
        registry.Add("concat", CatalogScalar, "ANY[]", ["list:ANY[]"], "ANY[]");
        return registry._rows;
    }

    /// <summary>Spells the SQL catalog stability labels.</summary>
    /// <param name="volatility">Result stability.</param>
    /// <returns>SQL metadata label.</returns>
    internal static string Stability(ScalarVolatility volatility) => volatility switch
    {
        ScalarVolatility.Stable => "STABLE",
        ScalarVolatility.Volatile => "VOLATILE",
        _ => "IMMUTABLE",
    };

    /// <summary>Registers scalar aliases with one shared signature.</summary>
    /// <param name="names">Space-separated names.</param>
    /// <param name="result">SQL return type.</param>
    /// <param name="parameters">Named SQL types.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Scalar(string names, string result, params ReadOnlySpan<string> parameters) =>
        Add(names, CatalogScalar, result, parameters);

    /// <summary>Registers aggregate aliases with one shared signature.</summary>
    /// <param name="names">Space-separated names.</param>
    /// <param name="result">SQL return type.</param>
    /// <param name="parameters">Named SQL types.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Aggregate(string names, string result, params ReadOnlySpan<string> parameters) =>
        Add(names, "aggregate", result, parameters);

    /// <summary>Registers table aliases with one shared signature.</summary>
    /// <param name="names">Space-separated names.</param>
    /// <param name="result">SQL return type.</param>
    /// <param name="parameters">Named SQL types.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Table(string names, string result, params ReadOnlySpan<string> parameters) =>
        Add(names, "table", result, parameters);

    /// <summary>Registers window functions with one shared signature.</summary>
    /// <param name="names">Space-separated names.</param>
    /// <param name="result">SQL return type.</param>
    /// <param name="parameters">Named SQL types.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Window(string names, string result, params ReadOnlySpan<string> parameters) =>
        Add(names, "window", result, parameters);

    /// <summary>Registers a function with variable arity or context-dependent behavior.</summary>
    /// <param name="names">Space-separated names.</param>
    /// <param name="kind">Function category.</param>
    /// <param name="result">SQL return type.</param>
    /// <param name="parameters">Required named SQL types.</param>
    /// <param name="varargs">Repeated type after the required parameters.</param>
    /// <param name="volatility">Result stability.</param>
    /// <param name="sideEffects">Whether evaluation has side effects.</param>
    internal void Add(
        string names,
        string kind,
        string result,
        ReadOnlySpan<string> parameters,
        string? varargs = null,
        ScalarVolatility volatility = ScalarVolatility.Immutable,
        bool sideEffects = false)
    {
        var labels = new string[parameters.Length];
        var types = new string[parameters.Length];
        for (var index = 0; index < parameters.Length; index++)
        {
            var parameter = parameters[index];
            var separator = parameter.IndexOf(':');
            labels[index] = parameter[..separator];
            types[index] = parameter[(separator + 1)..];
        }

        var arguments = Array.AsReadOnly(labels);
        var declarations = Array.AsReadOnly(types);
        foreach (var name in names.Split(' '))
        {
            _rows.Add([SqlInformation.Catalog, 0, SqlInformation.Schema, name, SqlFunctionAliases.Canonical(kind, name), kind, null, null, null, result,
                arguments, declarations, varargs, null, sideEffects, true, FirstIdentity - _rows.Count, null, Stability(volatility), null, false]);
        }
    }
}
