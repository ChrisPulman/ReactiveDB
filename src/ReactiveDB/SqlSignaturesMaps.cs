// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Registers map, struct and union scalar signatures.</summary>
internal static class SqlSignaturesMaps
{
    /// <summary>Registers implemented fixed arities and representative variadic arities.</summary>
    /// <param name="registry">Signature destination.</param>
    internal static void Register(SqlSignatureRegistry registry)
    {
        const string any = "ANY";
        const string boolean = "BOOLEAN";
        const string mapParameter = "map:ANY";
        const string key = "key:ANY";
        const string value = "value:ANY";
        const string record = "record:ANY";
        const string field = "field:VARCHAR";
        registry.Scalar("map", any);
        registry.Scalar("map", any, "keys:ANY", "values:ANY");
        registry.Scalar("map_keys map_values map_entries", any, mapParameter);
        registry.Scalar("map_from_entries", any, "entries:ANY");
        registry.Scalar("cardinality", "BIGINT", mapParameter);
        registry.Scalar("map_extract element_at map_extract_value", any, mapParameter, key);
        registry.Scalar("map_contains", boolean, mapParameter, key);
        registry.Scalar("map_contains_value", boolean, mapParameter, value);
        registry.Scalar("map_contains_entry", boolean, mapParameter, key, value);
        registry.Scalar("map_concat", any, "left:ANY", "right:ANY");
        registry.Scalar("switch", any, key, mapParameter);
        registry.Scalar("switch", any, key, mapParameter, "default:ANY");
        registry.Scalar("struct_pack", any, value);
        registry.Scalar("struct_extract", any, record, field);
        registry.Scalar("struct_extract_at", any, record, "index:ANY");
        registry.Scalar("struct_keys", "VARCHAR[]", record);
        registry.Scalar("struct_values", any, record);
        registry.Scalar("struct_contains", boolean, record, value);
        registry.Scalar("struct_position struct_indexof", "INTEGER", record, value);
        registry.Scalar("struct_update struct_insert", any, record, value);
        registry.Scalar("struct_concat", any, record);
        registry.Scalar("remap_struct", any, "source:ANY", "target:ANY", "mapping:ANY", "defaults:ANY");
        registry.Scalar("union_value", any, value);
        registry.Scalar("union_tag", "VARCHAR", "union:ANY");
        registry.Scalar("union_extract", any, "union:ANY", field);
    }
}
