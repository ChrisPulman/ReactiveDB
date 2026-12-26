// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Registers functions that use statement, connection or external state.</summary>
internal static class SqlSignaturesContext
{
    /// <summary>Catalog declaration for <c>BIGINT</c>.</summary>
    private const string BigInt = "BIGINT";

    /// <summary>Adds contextual scalar and catalog table signatures.</summary>
    /// <param name="registry">Signature destination.</param>
    internal static void Register(SqlSignatureRegistry registry)
    {
        const string scalar = "scalar";
        const ScalarVolatility stable = ScalarVolatility.Stable;
        const ScalarVolatility volatileResult = ScalarVolatility.Volatile;
        registry.Add("current_schemas", scalar, "VARCHAR[]", ["include_implicit:BOOLEAN"], volatility: stable);
        registry.Add("in_search_path", scalar, "BOOLEAN", ["catalog:VARCHAR", "schema:VARCHAR"], volatility: stable);
        registry.Add("getvariable", scalar, "ANY", ["name:VARCHAR"], volatility: stable);
        registry.Add("today", scalar, "DATE", [], volatility: stable);
        registry.Add("get_current_time current_localtime", scalar, "TIME", [], volatility: stable);
        registry.Add("now transaction_timestamp get_current_timestamp", scalar, "TIMESTAMPTZ", [], volatility: stable);
        registry.Add("current_localtimestamp", scalar, "TIMESTAMP", [], volatility: stable);
        registry.Add("txid_current current_query_id", scalar, "UBIGINT", [], volatility: stable);
        registry.Add("current_query", scalar, "VARCHAR", [], volatility: stable);
        registry.Add("uuid uuidv4 uuidv7 gen_random_uuid", scalar, "UUID", [], volatility: volatileResult);
        registry.Add("random", scalar, "DOUBLE", [], volatility: volatileResult, sideEffects: true);
        registry.Add("setseed", scalar, "NULL", ["seed:DOUBLE"], volatility: volatileResult, sideEffects: true);
        registry.Add("nextval", scalar, BigInt, ["sequence:VARCHAR"], volatility: volatileResult, sideEffects: true);
        registry.Add("currval", scalar, BigInt, ["sequence:VARCHAR"], volatility: volatileResult);
        registry.Add("sleep_ms", scalar, "NULL", ["milliseconds:BIGINT"], volatility: volatileResult, sideEffects: true);
        registry.Add("checkpoint force_checkpoint", "call", "VOID", [], volatility: volatileResult, sideEffects: true);
        registry.Add("checkpoint force_checkpoint", "call", "VOID", ["database:VARCHAR"], volatility: volatileResult, sideEffects: true);
        registry.Add("get_block_size", scalar, BigInt, ["database:VARCHAR"], volatility: stable);
        registry.Add(
            "reactivedb_pragma_database_list reactivedb_pragma_show_tables "
            + "reactivedb_pragma_show_tables_expanded reactivedb_pragma_version reactivedb_pragma_platform",
            "table",
            "TABLE",
            [],
            volatility: stable);
    }
}
