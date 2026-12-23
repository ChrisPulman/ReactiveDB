// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Registers implemented JSON scalar signatures.</summary>
internal static class SqlSignaturesJson
{
    /// <summary>JSON result type.</summary>
    private const string Json = "JSON";

    /// <summary>Text result type.</summary>
    private const string Text = "VARCHAR";

    /// <summary>Boolean result type.</summary>
    private const string Boolean = "BOOLEAN";

    /// <summary>Document parameter.</summary>
    private const string Document = "document:JSON";

    /// <summary>JSON path parameter.</summary>
    private const string Path = "path:VARCHAR";

    /// <summary>Generic SQL value parameter.</summary>
    private const string Value = "value:ANY";

    /// <summary>Adds scalar JSON functions to the built-in catalog.</summary>
    /// <param name="registry">Signature destination.</param>
    internal static void Register(SqlSignatureRegistry registry)
    {
        Inspect(registry);
        Extract(registry);
        Edit(registry);
        Construct(registry);
    }

    /// <summary>Adds document inspection signatures.</summary>
    /// <param name="registry">Signature destination.</param>
    private static void Inspect(SqlSignatureRegistry registry)
    {
        registry.Scalar("json_valid", Boolean, "document:VARCHAR");
        registry.Scalar("json_structure", Json, Document);
        registry.Scalar("json_type", Text, Document);
        registry.Scalar("json_type", Text, Document, Path);
        registry.Scalar("json_array_length", "UBIGINT", Document);
        registry.Scalar("json_array_length", "UBIGINT", Document, Path);
        registry.Scalar("json_keys", "VARCHAR[]", Document);
        registry.Scalar("json_keys", "VARCHAR[]", Document, Path);
        registry.Scalar("json_contains", Boolean, Document, "candidate:JSON");
    }

    /// <summary>Adds scalar-path extraction signatures.</summary>
    /// <param name="registry">Signature destination.</param>
    private static void Extract(SqlSignatureRegistry registry)
    {
        registry.Scalar("json_extract json_extract_path", Json, Document, Path);
        registry.Scalar("json_extract_string json_extract_path_text", Text, Document, Path);
        registry.Scalar("json_value", Json, Document, Path);
        registry.Scalar("json_exists", Boolean, Document, Path);
        registry.Scalar("json_transform from_json json_transform_strict from_json_strict", "ANY", Document, "structure:VARCHAR");
    }

    /// <summary>Adds fixed-arity JSON editing and merge signatures.</summary>
    /// <param name="registry">Signature destination.</param>
    private static void Edit(SqlSignatureRegistry registry)
    {
        registry.Scalar("json_set json_insert json_replace", Json, Document, Path, Value);
        registry.Scalar("json_remove", Json, Document, Path);
        registry.Scalar("json_merge_patch json_deep_merge json_merge_patch_diff", Json, Document, "patch:JSON");
    }

    /// <summary>Adds unary conversion and normalization signatures.</summary>
    /// <param name="registry">Signature destination.</param>
    private static void Construct(SqlSignatureRegistry registry)
    {
        registry.Scalar("to_json json_quote", Json, Value);
        registry.Scalar("json", Json, "document:VARCHAR");
        registry.Scalar("json_pretty", Text, Document);
        registry.Scalar("json_normalize json_strip_nulls", Json, Document);
    }
}
