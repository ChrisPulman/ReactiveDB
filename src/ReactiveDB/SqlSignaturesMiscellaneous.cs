// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Registers scalar signatures for expression forms and utility functions.</summary>
internal static class SqlSignaturesMiscellaneous
{
    /// <summary>Catalog declaration for <c>maximum:ANY</c>.</summary>
    private const string Maximum = "maximum:ANY";

    /// <summary>Catalog declaration for <c>minimum:ANY</c>.</summary>
    private const string Minimum = "minimum:ANY";

    /// <summary>Catalog declaration for <c>paths:ANY[]</c>.</summary>
    private const string Paths = "paths:ANY[]";

    /// <summary>Catalog declaration for <c>ANY</c>.</summary>
    private const string Any = "ANY";

    /// <summary>Catalog declaration for <c>ANY[]</c>.</summary>
    private const string AnyList = "ANY[]";

    /// <summary>Catalog declaration for <c>VARCHAR[]</c>.</summary>
    private const string VarcharList = "VARCHAR[]";

    /// <summary>Catalog declaration for <c>VARCHAR</c>.</summary>
    private const string Varchar = "VARCHAR";

    /// <summary>Catalog declaration for <c>INTEGER</c>.</summary>
    private const string Integer = "INTEGER";

    /// <summary>Catalog declaration for <c>BOOLEAN</c>.</summary>
    private const string Boolean = "BOOLEAN";

    /// <summary>Catalog declaration for <c>BIGINT</c>.</summary>
    private const string BigInt = "BIGINT";

    /// <summary>Adds scalar signatures across the existing expression binders.</summary>
    /// <param name="registry">Signature destination.</param>
    internal static void Register(SqlSignatureRegistry registry)
    {
        const string any = "ANY";
        const string value = "value:ANY";
        const string text = "VARCHAR";
        const string source = "string:VARCHAR";
        const string scalar = "scalar";
        registry.Scalar("typeof pg_typeof alias", text, value);
        registry.Scalar("get_type", "TYPE", value);
        registry.Scalar("cast_to_type", any, value, "target:ANY");
        registry.Scalar("replace_type", any, value, "source:TYPE", "target:TYPE");
        registry.Scalar("cast try_cast", any, value, "target:TYPE");
        registry.Scalar("can_cast_implicitly", Boolean, "source:ANY", "target:ANY");
        registry.Scalar("ifnull nullif", any, "left:ANY", "right:ANY");
        registry.Scalar("if", any, "condition:BOOLEAN", "then:ANY", "else:ANY");
        registry.Scalar("try", any, value);
        registry.Add("coalesce greatest least", scalar, any, [value], any);
        registry.Add("constant_or_null", scalar, any, [value, "operand:ANY"], any);
        registry.Add("create_sort_key", scalar, "BLOB", [value, "order:VARCHAR"], any);
        registry.Scalar("enum_code", Integer, value);
        registry.Scalar("enum_first enum_last", text, value);
        registry.Scalar("enum_range", VarcharList, value);
        registry.Scalar("enum_range_boundary", VarcharList, "lower:ANY", "upper:ANY");
        registry.Scalar("timezone_version version", text);
        registry.Scalar("is_histogram_other_bin", Boolean, value);
        registry.Scalar("icu_sort_key", "BLOB", source, "collation:VARCHAR");
        registry.Scalar("stats", "STRUCT(type VARCHAR, min VARCHAR, max VARCHAR, has_null BOOLEAN, has_no_null BOOLEAN)", value);
        registry.Scalar("error", "NULL", "message:VARCHAR");
        registry.Scalar("starts_with prefix ends_with suffix contains", Boolean, source, "part:VARCHAR");
        registry.Scalar("split str_split string_split string_to_array", VarcharList, source, "separator:VARCHAR");
        registry.Scalar("url_encode url_decode", text, source);
        registry.Scalar("replace", text, source, "search:VARCHAR", "replacement:VARCHAR");
        registry.Scalar("position", Integer, source, "substring:VARCHAR");
        registry.Scalar("format_bytes formatreadablesize pg_size_pretty formatreadabledecimalsize", text, "bytes:ANY");
        registry.Scalar("parse_formatted_bytes", BigInt, source);
        registry.Add("format printf", scalar, text, ["format:VARCHAR"], any);
        registry.Scalar("decimal_division", "DECIMAL(38,6)", "dividend:ANY", "divisor:ANY");
        registry.Scalar("decimal_division", "DECIMAL", "dividend:ANY", "divisor:ANY", "scale:INTEGER");
        registry.Scalar("timetz_byte_comparable", "UBIGINT", "value:TIME WITH TIME ZONE");
        registry.Scalar("array_to_json row_to_json", "JSON", value);
        registry.Scalar("to_base", text, "value:BIGINT", "base:INTEGER");
        registry.Scalar("to_base", text, "value:BIGINT", "base:INTEGER", "minimum_length:INTEGER");
        registry.Scalar("bar", text, value, Minimum, Maximum);
        registry.Scalar("bar", text, value, Minimum, Maximum, "width:BIGINT");
        registry.Scalar("format_sql", text, source);
        registry.Scalar("equi_width_bins", AnyList, Minimum, Maximum, "count:BIGINT");
        registry.Scalar("equi_width_bins", AnyList, Minimum, Maximum, "count:BIGINT", "nice:BOOLEAN");
        registry.Add("row", scalar, "TUPLE", [value], any);
        registry.Add("list_concat list_cat array_concat array_cat", scalar, AnyList, [], AnyList);
        registry.Scalar("extract", any, "part:VARCHAR", value);
        registry.Add("make_type", scalar, "TYPE", ["name:VARCHAR"], any);
        registry.Add("age", scalar, "INTERVAL", [value], volatility: ScalarVolatility.Stable);
        registry.Scalar(
            "y yr yrs years mon mons months d dayofmonth days h hr hrs hours m min mins minutes s sec secs seconds msec msecs "
            + "msecond mseconds milliseconds ms usec usecs usecond useconds microseconds us quarters",
            any,
            value);
        RegisterCollectionSignatures(registry);
        RegisterVariantSignatures(registry);
    }

    /// <summary>Adds list construction and inspection signatures.</summary>
    /// <param name="registry">Signature destination.</param>
    private static void RegisterCollectionSignatures(SqlSignatureRegistry registry)
    {
        const string scalar = "scalar";
        const string list = "list:ANY[]";
        const string names = "list_aggregate list_aggr array_aggregate array_aggr";
        const string function = "function:VARCHAR";
        registry.Scalar("array_lower array_upper", Integer, list, "dimension:INTEGER");
        registry.Scalar("array_ndims", Integer, list);
        registry.Add("list_value list_pack array_value unpivot_list", scalar, AnyList, [], Any);
        registry.Add("list_zip array_zip", scalar, "TUPLE[]", [list], Any);
        registry.Scalar(names, Any, list, function);
        registry.Scalar(names, Any, list, function, "parameter:ANY");
        registry.Scalar(names, Any, list, function, "parameter:ANY", "second_parameter:ANY");
        registry.Scalar("array_mad", Any, list);
        registry.Scalar("list_transform array_transform list_apply array_apply", AnyList, list, "transform:LAMBDA");
        registry.Scalar("list_filter array_filter", AnyList, list, "predicate:LAMBDA");
        registry.Scalar("list_reduce array_reduce", Any, list, "reducer:LAMBDA");
        registry.Scalar("list_reduce array_reduce", Any, list, "reducer:LAMBDA", "initial:ANY");
    }

    /// <summary>Adds variant inspection and extraction signatures.</summary>
    /// <param name="registry">Signature destination.</param>
    private static void RegisterVariantSignatures(SqlSignatureRegistry registry)
    {
        const string root = "value:VARIANT";
        const string path = "path:ANY";
        registry.Scalar("variant_typeof variant_type", Varchar, root);
        registry.Scalar("variant_type", Varchar, root, path);
        registry.Scalar("variant_normalize", "VARIANT", root);
        registry.Scalar("variant_comparator", "BLOB", root);
        registry.Scalar("variant_keys", VarcharList, root);
        registry.Scalar("variant_keys", VarcharList, root, path);
        registry.Scalar("variant_array_length", BigInt, root);
        registry.Scalar("variant_array_length", BigInt, root, path);
        registry.Scalar("variant_extract", "VARIANT", root, path);
        registry.Scalar("variant_extract", "VARIANT[]", root, Paths);
        registry.Scalar("variant_extract_string", Varchar, root, path);
        registry.Scalar("variant_extract_string", VarcharList, root, Paths);
        registry.Scalar("variant_exists", Boolean, root, path);
        registry.Scalar("variant_exists", "BOOLEAN[]", root, Paths);
        registry.Scalar("variant_contains", Boolean, root, "target:VARIANT");
    }
}
