// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Declared signatures of native SQL functions.</summary>
internal static class SqlBuiltInFunctions
{
    /// <summary>SQL metadata value.</summary>
    private const string BigIntType = "BIGINT";

    /// <summary>SQL metadata value.</summary>
    private const string DoubleType = "DOUBLE";

    /// <summary>SQL single-precision metadata value.</summary>
    private const string FloatType = "FLOAT";

    /// <summary>SQL Boolean metadata value.</summary>
    private const string BooleanType = "BOOLEAN";

    /// <summary>SQL metadata value.</summary>
    private const string DecimalType = "DECIMAL";

    /// <summary>SQL metadata value.</summary>
    private const string TextType = "VARCHAR";

    /// <summary>SQL metadata value.</summary>
    private const string ScalarKind = "scalar";

    /// <summary>SQL metadata value.</summary>
    private const string AggregateKind = "aggregate";

    /// <summary>SQL metadata value.</summary>
    private const string ValueParameter = "value";

    /// <summary>Adjacent floating-point function name.</summary>
    private const string NextAfter = "nextafter";

    /// <summary>Adjacent-value source parameter.</summary>
    private const string SourceParameter = "source";

    /// <summary>Adjacent-value target parameter.</summary>
    private const string TargetParameter = "target";

    /// <summary>Built-in signatures are independent of the catalog and shared by every scan.</summary>
    private static readonly object?[][] Signatures = [.. CreateRows(), .. SqlSignatureRegistry.Create()];

    /// <summary>Enumerates implemented native signatures.</summary>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Native function catalog rows.</returns>
    internal static IEnumerable<object?[]> Rows(CancellationToken token)
    {
        foreach (var signature in Signatures)
        {
            token.ThrowIfCancellationRequested();
            yield return signature;
        }
    }

    /// <summary>Constructs the built-in catalog once.</summary>
    /// <returns>Private immutable metadata rows.</returns>
    private static IEnumerable<object?[]> CreateRows()
    {
        var identity = -1;
        foreach (var type in new[] { "INTEGER", BigIntType, DoubleType, DecimalType })
        {
            foreach (var name in new[] { "abs", "ceil", "ceiling", "floor" })
            {
                var result = SqlSignaturesMath.UnaryResult(name, type);
                yield return Row(identity, name, ScalarKind, result, [ValueParameter], [type]);
                identity--;
            }
        }

        foreach (var name in new[] { "sin", "cos", "tan", "cot", "asin", "acos", "atan", "sinh", "cosh", "tanh", "degrees", "radians" })
        {
            yield return Row(identity, name, ScalarKind, DoubleType, [ValueParameter], [DoubleType]);
            identity--;
        }

        foreach (var name in new[] { "lower", "upper", "lcase", "ucase", "sqlite_lower", "sqlite_upper", "sqlite_trim", "sqlite_ltrim", "sqlite_rtrim" })
        {
            yield return Row(identity, name, ScalarKind, TextType, ["string"], [TextType]);
            identity--;
        }

        foreach (var name in new[] { "length", "char_length", "character_length", "len", "strlen", "bit_length" })
        {
            yield return Row(identity, name, ScalarKind, BigIntType, ["string"], [TextType]);
            identity--;
        }

        foreach (var name in new[] { "count", "min", "max", "first", "last" })
        {
            yield return Row(identity, name, AggregateKind, AggregateResult(name), [ValueParameter], ["ANY"]);
            identity--;
        }

        foreach (var type in new[] { BigIntType, DoubleType, DecimalType })
        {
            yield return Row(identity, "sum", AggregateKind, DecimalType, [ValueParameter], [type]);
            identity--;
            yield return Row(identity, "avg", AggregateKind, DecimalType, [ValueParameter], [type]);
            identity--;
        }

        foreach (var row in CatalogRows(identity))
        {
            yield return row;
        }
    }

    /// <summary>Lists catalog lookup signatures.</summary>
    /// <param name="identity">Next available signature identifier.</param>
    /// <returns>Scalar and table function signatures.</returns>
    private static IEnumerable<object?[]> CatalogRows(int identity)
    {
        foreach (var name in new[] { "current_schema", "current_database", "current_catalog" })
        {
            yield return Row(identity, name, ScalarKind, TextType, [], [], ScalarVolatility.Stable);
            identity--;
        }

        yield return Row(identity, "current_setting", ScalarKind, TextType, ["setting_name"], [TextType], ScalarVolatility.Stable);
        identity--;
        foreach (var suffix in new[]
        {
            "tables", "columns", "schemas", "views", "constraints", "indexes", "dependencies", "sequences",
            "functions", "prepared_statements", "settings", "variables", "rejects", "reject_scans", "index_methods", "version", "keywords", "types", "databases",
            "logs", "log_status",
        })
        {
            yield return Row(identity, $"reactivedb_{suffix}", "table", "TABLE", [], [], ScalarVolatility.Stable);
            identity--;
        }

        foreach (var type in new[] { FloatType, DoubleType })
        {
            foreach (var name in new[] { "isfinite", "isinf", "isnan", "signbit" })
            {
                yield return Row(identity, name, ScalarKind, BooleanType, [ValueParameter], [type]);
                identity--;
            }

            yield return Row(identity, NextAfter, ScalarKind, type, [SourceParameter, TargetParameter], [type, type]);
            identity--;
        }

        yield return Row(identity, NextAfter, ScalarKind, DoubleType, [SourceParameter, TargetParameter], [FloatType, DoubleType]);
        identity--;
        yield return Row(identity, NextAfter, ScalarKind, DoubleType, [SourceParameter, TargetParameter], [DoubleType, FloatType]);
    }

    /// <summary>Gets the polymorphic aggregate result.</summary>
    /// <param name="name">Aggregate name.</param>
    /// <returns>Declared result type.</returns>
    private static string AggregateResult(string name) => name == "count" ? BigIntType : "ANY";

    /// <summary>Creates a catalog row without claiming unavailable documentation.</summary>
    /// <param name="identity">Stable negative native identity.</param>
    /// <param name="name">SQL name.</param>
    /// <param name="kind">Function kind.</param>
    /// <param name="result">Result type.</param>
    /// <param name="parameters">Parameter names.</param>
    /// <param name="types">Parameter types.</param>
    /// <param name="volatility">Result stability.</param>
    /// <returns>Catalog row.</returns>
    private static object?[] Row(int identity, string name, string kind, string result, string[] parameters, string[] types, ScalarVolatility volatility = ScalarVolatility.Immutable) =>
        [SqlInformation.Catalog, 0, SqlInformation.Schema, name, SqlFunctionAliases.Canonical(kind, name), kind, null, null, null, result,
            Array.AsReadOnly(parameters), Array.AsReadOnly(types), null, null, false, true, identity, null, SqlSignatureRegistry.Stability(volatility), null, false];
}
