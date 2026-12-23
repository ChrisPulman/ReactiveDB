// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Registers implemented general aggregate signatures beyond the original built-in catalog.</summary>
internal static class SqlSignaturesAggregates
{
    /// <summary>The polymorphic result declaration.</summary>
    private const string Any = "ANY";

    /// <summary>The polymorphic list result declaration.</summary>
    private const string List = "ANY[]";

    /// <summary>The polymorphic input parameter.</summary>
    private const string Value = "value:ANY";

    /// <summary>The comparison input parameter.</summary>
    private const string Key = "key:ANY";

    /// <summary>The constant ranked result count.</summary>
    private const string Count = "count:BIGINT";

    /// <summary>The text aggregate result declaration.</summary>
    private const string Text = "VARCHAR";

    /// <summary>Registers ordinary aggregates and scalar or ranked associated extrema.</summary>
    /// <param name="registry">Signature destination.</param>
    internal static void Register(SqlSignatureRegistry registry)
    {
        registry.Aggregate("countif count_if", "BIGINT", "condition:BOOLEAN");
        registry.Aggregate("bool_and bool_or", "BOOLEAN", "condition:BOOLEAN");
        registry.Aggregate("arbitrary any_value", Any, Value);
        registry.Aggregate("list array_agg", List, Value);
        registry.Aggregate("product", "DOUBLE", Value);
        registry.Aggregate("sum_no_overflow", Any, Value);
        registry.Aggregate("min max", List, Value, Count);
        registry.Aggregate("string_agg group_concat listagg", Text, Value);
        registry.Aggregate("string_agg group_concat listagg", Text, Value, "separator:VARCHAR");
        registry.Aggregate("arg_min argmin min_by arg_max argmax max_by arg_min_null arg_max_null arg_min_nulls_last arg_max_nulls_last", Any, Value, Key);
        registry.Aggregate("arg_min argmin min_by arg_max argmax max_by arg_min_nulls_last arg_max_nulls_last", List, Value, Key, Count);
    }
}
