// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;

namespace ReactiveDB;

/// <summary>Names the canonical function behind each alternative spelling in the function catalog.</summary>
internal static class SqlFunctionAliases
{
    /// <summary>Scalar functions as a canonical name followed by the names bound to the same operation.</summary>
    private static readonly string[] ScalarGroups =
    [
        "ceil ceiling", "pow power", "gcd greatest_common_divisor", "lcm least_common_multiple", "round_even round_bankers roundbankers",
        "lower lcase", "upper ucase", "length len char_length character_length", "unicode ord", "substring substr", "substring_grapheme substr_grapheme",
        "starts_with prefix", "ends_with suffix", "instr strpos position", "levenshtein editdist3", "hamming mismatches",
        "string_split split str_split string_to_array", "string_split_regex str_split_regex regexp_split_to_array",
        "hex to_hex", "bin to_binary", "unhex from_hex", "unbin from_binary", "to_base64 base64", "format_bytes formatreadablesize pg_size_pretty",
        "year y yr yrs years", "quarter quarters", "month mon mons months", "week w weeks weekofyear", "day d days dayofmonth", "dayofweek dow weekday", "dayofyear doy",
        "hour h hr hrs hours", "minute m min mins minutes", "second s sec secs seconds", "millisecond ms msec msecs msecond mseconds milliseconds",
        "microsecond us usec usecs usecond useconds microseconds", "date_part datepart", "date_trunc datetrunc", "date_diff datediff", "date_sub datesub",
        "now transaction_timestamp get_current_timestamp", "get_current_time current_localtime", "current_database current_catalog", "uuid uuidv4 gen_random_uuid",
        "to_json json_quote", "json_extract json_extract_path", "json_extract_string json_extract_path_text", "json_transform from_json",
        "json_transform_strict from_json_strict", "map_extract element_at", "struct_position struct_indexof", "st_npoints st_numpoints", "st_aswkb st_asbinary",
        "list_value list_pack array_value unpivot_list", "list_concat list_cat array_concat array_cat", "list_extract list_element array_extract",
        "list_contains list_has array_contains array_has", "list_position list_indexof array_position array_indexof", "list_has_any array_has_any",
        "list_has_all array_has_all", "list_select array_select", "list_where array_where", "list_intersect array_intersect", "list_reverse array_reverse",
        "list_append array_append array_push_back", "list_prepend array_prepend", "list_resize array_resize", "list_slice array_slice", "list_sort array_sort",
        "list_reverse_sort array_reverse_sort", "list_grade_up array_grade_up grade_up", "list_distinct array_distinct", "list_unique array_unique",
        "list_zip array_zip", "list_transform array_transform list_apply array_apply", "list_filter array_filter", "list_reduce array_reduce",
        "list_aggregate list_aggr array_aggregate array_aggr", "list_distance array_distance", "list_cosine_similarity array_cosine_similarity",
        "list_cosine_distance array_cosine_distance", "list_inner_product list_dot_product array_inner_product array_dot_product",
        "list_negative_inner_product list_negative_dot_product array_negative_inner_product array_negative_dot_product",
        "list_avg list_mean", "list_first list_arbitrary", "list_list list_array_agg", "list_string_agg list_group_concat list_listagg",
        "list_bitstring_agg list_bitstring", "list_fsum list_kahan_sum list_sumkahan", "list_geomean list_geometric_mean", "list_quantile_disc list_quantile",
        "list_var_pop list_variance_pop", "list_var_samp list_var_sample list_variance", "list_stddev_samp list_stddev",
    ];

    /// <summary>Aggregate functions as a canonical name followed by the names bound to the same operation.</summary>
    private static readonly string[] AggregateGroups =
    [
        "avg mean", "first arbitrary", "list array_agg", "string_agg group_concat listagg", "countif count_if", "arg_min argmin min_by", "arg_max argmax max_by",
        "fsum kahan_sum sumkahan", "geomean geometric_mean", "weighted_avg wavg", "quantile_disc quantile", "var_pop variance_pop",
        "var_samp var_sample variance", "stddev_samp stddev", "grouping grouping_id",
    ];

    /// <summary>Canonical names by function kind and alternative name.</summary>
    private static readonly FrozenDictionary<(string Kind, string Name), string> Names = Create();

    /// <summary>Gets the number of alternative names.</summary>
    internal static int Count => Names.Count;

    /// <summary>Finds the canonical name of a function.</summary>
    /// <param name="kind">Catalog function kind.</param>
    /// <param name="name">Registered name.</param>
    /// <returns>Canonical name, or null when the function is not an alias.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string? Canonical(string kind, string name) => Names.GetValueOrDefault((kind, name));

    /// <summary>Indexes every alternative spelling.</summary>
    /// <returns>Canonical names.</returns>
    private static FrozenDictionary<(string Kind, string Name), string> Create()
    {
        var names = new Dictionary<(string Kind, string Name), string>();
        Add(names, "scalar", ScalarGroups);
        Add(names, "aggregate", AggregateGroups);
        Add(names, "window", ["dense_rank rank_dense"]);
        Add(names, "table", ["read_csv read_csv_auto", "read_json read_json_auto", "read_ndjson read_ndjson_auto", "read_parquet parquet_scan"]);
        return names.ToFrozenDictionary();
    }

    /// <summary>Indexes the groups of one function kind.</summary>
    /// <param name="names">Destination.</param>
    /// <param name="kind">Catalog function kind.</param>
    /// <param name="groups">Canonical names with their aliases.</param>
    private static void Add(Dictionary<(string Kind, string Name), string> names, string kind, string[] groups)
    {
        foreach (var group in groups)
        {
            var parts = group.Split(' ');
            foreach (var alias in parts.AsSpan(1))
            {
                names.Add((kind, alias), parts[0]);
            }
        }
    }
}
