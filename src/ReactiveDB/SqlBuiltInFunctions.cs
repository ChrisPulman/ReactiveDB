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

    /// <summary>True synonyms only. Signature groups also contain unrelated functions with identical types.</summary>
    private static readonly Dictionary<string, string> Aliases = new(StringComparer.Ordinal)
    {
        ["lcase"] = "lower",
        ["ucase"] = "upper",
        ["len"] = "length",
        ["char_length"] = "length",
        ["character_length"] = "length",
        ["ord"] = "unicode",
        ["substr"] = "substring",
        ["substr_grapheme"] = "substring_grapheme",
        ["strpos"] = "instr",
        ["position"] = "instr",
        ["prefix"] = "starts_with",
        ["suffix"] = "ends_with",
        ["split"] = "string_split",
        ["str_split"] = "string_split",
        ["string_to_array"] = "string_split",
        ["str_split_regex"] = "string_split_regex",
        ["regexp_split_to_array"] = "string_split_regex",
        ["to_hex"] = "hex",
        ["to_binary"] = "bin",
        ["from_hex"] = "unhex",
        ["from_binary"] = "unbin",
        ["base64"] = "to_base64",
        ["editdist3"] = "levenshtein",
        ["mismatches"] = "hamming",
        ["formatreadablesize"] = "format_bytes",
        ["pg_size_pretty"] = "format_bytes",
        ["ceiling"] = "ceil",
        ["list_has"] = "list_contains",
        ["array_contains"] = "list_contains",
        ["array_has"] = "list_contains",
        ["list_indexof"] = "list_position",
        ["array_position"] = "list_position",
        ["array_indexof"] = "list_position",
        ["list_element"] = "array_extract",
        ["list_extract"] = "array_extract",
        ["list_slice"] = "array_slice",
        ["grade_up"] = "list_grade_up",
        ["array_has_all"] = "list_has_all",
        ["array_has_any"] = "list_has_any",
        ["array_reverse"] = "list_reverse",
        ["array_unique"] = "list_unique",
        ["array_distinct"] = "list_distinct",
        ["array_intersect"] = "list_intersect",
        ["array_append"] = "list_append",
        ["array_push_back"] = "list_append",
        ["array_prepend"] = "list_prepend",
        ["array_resize"] = "list_resize",
        ["array_select"] = "list_select",
        ["array_where"] = "list_where",
        ["array_sort"] = "list_sort",
        ["array_reverse_sort"] = "list_reverse_sort",
        ["array_grade_up"] = "list_grade_up",
        ["power"] = "pow",
        ["greatest_common_divisor"] = "gcd",
        ["least_common_multiple"] = "lcm",
        ["round_bankers"] = "round_even",
        ["roundbankers"] = "round_even",
        ["element_at"] = "map_extract",
        ["struct_indexof"] = "struct_position",
        ["list_cat"] = "list_concat",
        ["array_concat"] = "list_concat",
        ["array_cat"] = "list_concat",
        ["list_pack"] = "list_value",
        ["list_apply"] = "list_transform",
        ["array_apply"] = "list_transform",
        ["array_transform"] = "list_transform",
        ["array_filter"] = "list_filter",
        ["array_reduce"] = "list_reduce",
        ["array_zip"] = "list_zip",
        ["list_aggr"] = "list_aggregate",
        ["array_aggregate"] = "list_aggregate",
        ["array_aggr"] = "list_aggregate",
        ["list_dot_product"] = "list_inner_product",
        ["array_dot_product"] = "array_inner_product",
        ["list_negative_dot_product"] = "list_negative_inner_product",
        ["array_negative_dot_product"] = "array_negative_inner_product",
        ["datepart"] = "date_part",
        ["datesub"] = "date_sub",
        ["datediff"] = "date_diff",
        ["datetrunc"] = "date_trunc",
        ["dayofmonth"] = "day",
        ["d"] = "day",
        ["days"] = "day",
        ["m"] = "minute",
        ["mins"] = "minute",
        ["minutes"] = "minute",
        ["mon"] = "month",
        ["mons"] = "month",
        ["months"] = "month",
        ["h"] = "hour",
        ["hr"] = "hour",
        ["hrs"] = "hour",
        ["hours"] = "hour",
        ["s"] = "second",
        ["sec"] = "second",
        ["secs"] = "second",
        ["seconds"] = "second",
        ["y"] = "year",
        ["yr"] = "year",
        ["yrs"] = "year",
        ["years"] = "year",
        ["w"] = "week",
        ["weeks"] = "week",
        ["weekofyear"] = "week",
        ["quarters"] = "quarter",
        ["milliseconds"] = "millisecond",
        ["ms"] = "millisecond",
        ["msec"] = "millisecond",
        ["msecs"] = "millisecond",
        ["msecond"] = "millisecond",
        ["mseconds"] = "millisecond",
        ["microseconds"] = "microsecond",
        ["us"] = "microsecond",
        ["usec"] = "microsecond",
        ["usecs"] = "microsecond",
        ["usecond"] = "microsecond",
        ["useconds"] = "microsecond",
        ["doy"] = "dayofyear",
        ["dow"] = "dayofweek",
        ["weekday"] = "dayofweek",
        ["rank_dense"] = "dense_rank",
        ["mean"] = "avg",
        ["list_mean"] = "list_avg",
        ["countif"] = "count_if",
        ["arbitrary"] = "first",
        ["list_arbitrary"] = "list_first",
        ["array_agg"] = "list",
        ["list_array_agg"] = "list_list",
        ["group_concat"] = "string_agg",
        ["list_group_concat"] = "list_string_agg",
        ["listagg"] = "string_agg",
        ["list_listagg"] = "list_string_agg",
        ["wavg"] = "weighted_avg",
        ["argmin"] = "arg_min",
        ["min_by"] = "arg_min",
        ["argmax"] = "arg_max",
        ["max_by"] = "arg_max",
        ["stddev"] = "stddev_samp",
        ["list_stddev"] = "list_stddev_samp",
        ["var_sample"] = "var_samp",
        ["list_var_sample"] = "list_var_samp",
        ["variance"] = "var_samp",
        ["list_variance"] = "list_var_samp",
        ["variance_pop"] = "var_pop",
        ["list_variance_pop"] = "list_var_pop",
        ["quantile"] = "quantile_disc",
        ["list_quantile"] = "list_quantile_disc",
        ["kahan_sum"] = "fsum",
        ["list_kahan_sum"] = "list_fsum",
        ["sumkahan"] = "fsum",
        ["list_sumkahan"] = "list_fsum",
        ["geometric_mean"] = "geomean",
        ["list_geometric_mean"] = "list_geomean",
        ["json_extract_path"] = "json_extract",
        ["json_extract_path_text"] = "json_extract_string",
        ["from_json"] = "json_transform",
        ["from_json_strict"] = "json_transform_strict",
        ["st_asbinary"] = "st_aswkb",
        ["st_numpoints"] = "st_npoints",
        ["parquet_scan"] = "read_parquet",
        ["list_count"] = "array_length",
    };

    /// <summary>Built-in signatures are independent of the catalog and shared by every scan.</summary>
    private static readonly object?[][] Signatures = [.. CreateRows(), .. SqlSignatureRegistry.Create()];

    /// <summary>Returns the canonical name for an alias.</summary>
    /// <param name="name">Registered function name.</param>
    /// <returns>Canonical name or null for a primary spelling.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string? AliasOf(string name) => Aliases.GetValueOrDefault(name);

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
        [SqlInformation.Catalog, 0, SqlInformation.Schema, name, AliasOf(name), kind, null, null, null, result,
            Array.AsReadOnly(parameters), Array.AsReadOnly(types), null, null, false, true, identity, null, SqlSignatureRegistry.Stability(volatility), null, false];
}
