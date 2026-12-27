// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Registers table sources bound by the SQL engine.</summary>
internal static class SqlSignaturesSources
{
    /// <summary>Catalog declaration for <c>column:VARCHAR</c>.</summary>
    private const string Column = "column:VARCHAR";

    /// <summary>Catalog declaration for <c>source:VARCHAR</c>.</summary>
    private const string Source = "source:VARCHAR";

    /// <summary>Catalog declaration for <c>histogram histogram_values</c>.</summary>
    private const string Histograms = "histogram histogram_values";

    /// <summary>Adds JSON, catalog, tokenizer and file sources.</summary>
    /// <param name="registry">Signature destination.</param>
    internal static void Register(SqlSignatureRegistry registry)
    {
        const string table = "TABLE";
        const string query = "query_table";
        const string tableKind = "table";
        registry.Table("json_each json_tree", table, "document:JSON");
        registry.Table("json_each json_tree", table, "document:JSON", "path:VARCHAR");
        registry.Table(Histograms, table, Source, Column);
        registry.Table(Histograms, table, Source, Column, "bin_count:BIGINT");
        registry.Table(Histograms, table, Source, Column, "bin_count:BIGINT", "technique:VARCHAR");
        registry.Add("repeat_row", tableKind, table, ["value:ANY", "num_rows:BIGINT"], "ANY");
        registry.Add(query, tableKind, table, ["relation:VARCHAR"], volatility: ScalarVolatility.Stable);
        registry.Add(query, tableKind, table, ["relations:VARCHAR[]"], volatility: ScalarVolatility.Stable);
        registry.Add(query, tableKind, table, ["relations:VARCHAR[]", "by_name:BOOLEAN"], volatility: ScalarVolatility.Stable);
        registry.Table("sql_tokenize", "TABLE(start BIGINT, token_type VARCHAR, word VARCHAR)", "sql:VARCHAR");
        registry.Table("regexp_split_to_table", "TABLE(VARCHAR)", "string:VARCHAR", "pattern:VARCHAR");
        registry.Table("regexp_split_to_table", "TABLE(VARCHAR)", "string:VARCHAR", "pattern:VARCHAR", "options:VARCHAR");
        registry.Add("pragma_database_size pragma_metadata_info reactivedb_database_size", tableKind, table, [], volatility: ScalarVolatility.Stable);
        registry.Add("pragma_table_info pragma_storage_info", tableKind, table, ["table_name:VARCHAR"], volatility: ScalarVolatility.Stable);
        registry.Add("pragma_storage_info", tableKind, table, ["table_name:VARCHAR", "include_segment_info:BOOLEAN"], volatility: ScalarVolatility.Stable);
        const string files = "read_csv read_csv_auto read_json read_json_auto read_json_objects read_ndjson read_ndjson_auto read_ndjson_objects read_parquet parquet_scan "
            + "parquet_file_metadata parquet_metadata parquet_schema parquet_kv_metadata read_text read_blob glob read_xlsx read_avro read_orc iceberg_scan delta_scan";
        registry.Add(files, tableKind, table, ["path:VARCHAR"], volatility: ScalarVolatility.Volatile);
        registry.Add(files, tableKind, table, ["paths:VARCHAR[]"], volatility: ScalarVolatility.Volatile);
    }
}
