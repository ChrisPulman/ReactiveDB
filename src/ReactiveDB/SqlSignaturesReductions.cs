// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Registers reduction signatures for the aggregate and ordered-set binders.</summary>
internal static class SqlSignaturesReductions
{
    /// <summary>Catalog declaration for <c>MAP&lt;ANY,UBIGINT&gt;</c>.</summary>
    private const string HistogramMap = "MAP<ANY,UBIGINT>";

    /// <summary>Catalog declaration for <c>list_reservoir_quantile</c>.</summary>
    private const string Reservoir = "list_reservoir_quantile";

    /// <summary>Catalog declaration for <c>ANY</c>.</summary>
    private const string Any = "ANY";

    /// <summary>Catalog declaration for <c>ANY[]</c>.</summary>
    private const string AnyList = "ANY[]";

    /// <summary>Catalog declaration for <c>DOUBLE</c>.</summary>
    private const string Double = "DOUBLE";

    /// <summary>Catalog declaration for <c>BIGINT</c>.</summary>
    private const string BigInt = "BIGINT";

    /// <summary>Adds grouped and ordered-set reductions.</summary>
    /// <param name="registry">Signature destination.</param>
    internal static void Register(SqlSignatureRegistry registry)
    {
        const string value = "value:ANY";
        const string map = "MAP<ANY,UBIGINT>";
        const string bins = "boundaries:ANY[]";
        registry.Aggregate("approx_count_distinct", BigInt, value);
        registry.Aggregate("mean", "DECIMAL", "value:DECIMAL");
        registry.Aggregate("mean", Double, "value:DOUBLE");
        registry.Aggregate("decimal_average", "DECIMAL", "value:DECIMAL");
        registry.Aggregate("fsum sumkahan kahan_sum favg geomean geometric_mean", Double, value);
        registry.Aggregate("histogram", map, value);
        registry.Aggregate("histogram histogram_exact", map, value, bins);
        registry.Aggregate("approx_top_k", AnyList, value, "k:BIGINT");
        registry.Aggregate("lttb", "STRUCT(x ANY,y ANY)[]", "x:ANY", "y:ANY", "size:BIGINT");
        registry.Aggregate("json_group_structure json_group_array", "JSON", value);
        registry.Aggregate("json_group_object", "JSON", "key:ANY", value);
        registry.Aggregate("variant_group_array", "VARIANT", value);
        registry.Aggregate("variant_group_object", "VARIANT", "key:ANY", value);
        registry.Aggregate("mode", Any);
        registry.Aggregate("percentile_cont percentile_disc", Any, "fraction:DOUBLE");
        registry.Aggregate("percentile_cont percentile_disc", AnyList, "fractions:DOUBLE[]");
        registry.Add("grouping grouping_id", "aggregate", BigInt, [value], Any);
        registry.Aggregate("count", BigInt);
        RegisterListReductions(registry);
    }

    /// <summary>Adds the scalar forms that reduce one list at a time.</summary>
    /// <param name="registry">Signature destination.</param>
    private static void RegisterListReductions(SqlSignatureRegistry registry)
    {
        const string list = "list:ANY[]";
        const string fraction = "fraction:DOUBLE";
        const string fractions = "fractions:DOUBLE[]";
        const string sample = "sample_size:INTEGER";
        const string quantiles = "list_quantile list_quantile_disc list_quantile_cont list_approx_quantile";
        registry.Scalar("list_histogram", HistogramMap, list);
        registry.Scalar("list_histogram_exact", HistogramMap, list, "boundaries:ANY[]");
        registry.Scalar("list_approx_top_k", AnyList, list, "k:BIGINT");
        registry.Scalar("list_approx_count_distinct", BigInt, list);
        registry.Scalar("list_entropy list_fsum list_sumkahan list_kahan_sum list_favg list_geomean list_geometric_mean list_product", Double, list);
        registry.Scalar(
            "list_var_pop list_variance_pop list_var_samp list_var_sample list_variance list_stddev_pop "
            + "list_stddev_samp list_stddev list_sem list_skewness list_kurtosis list_kurtosis_pop",
            Double,
            list);
        registry.Scalar(
            "list_sum list_sum_no_overflow list_min list_median list_mad list_mode list_max list_first "
            + "list_arbitrary list_last list_any_value list_bit_and list_bit_or list_bit_xor",
            Any,
            list);
        registry.Scalar("list_avg list_mean", Double, list);
        registry.Scalar("list_list list_array_agg", AnyList, list);
        registry.Scalar("list_bool_and list_bool_or", "BOOLEAN", list);
        registry.Scalar("list_string_agg list_group_concat list_listagg", "VARCHAR", list);
        registry.Scalar("list_bitstring list_bitstring_agg", "BIT", list);
        registry.Scalar("list_bitstring list_bitstring_agg", "BIT", list, "min:BIGINT", "max:BIGINT");
        registry.Scalar(quantiles, Any, list, fraction);
        registry.Scalar(quantiles, AnyList, list, fractions);
        registry.Scalar(Reservoir, Any, list);
        registry.Scalar(Reservoir, Any, list, fraction);
        registry.Scalar(Reservoir, Any, list, fraction, sample);
        registry.Scalar(Reservoir, AnyList, list, fractions);
        registry.Scalar(Reservoir, AnyList, list, fractions, sample);
    }
}
