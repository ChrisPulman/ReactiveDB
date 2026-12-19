// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Generates SQL statements that pass mutated JSON, path, GeoJSON, WKT and WKB text to document functions.</summary>
internal static class SqlDocumentMutations
{
    /// <summary>Statements generated per run.</summary>
    private const int CaseCount = 330;

    /// <summary>One in this many arguments is left unmodified.</summary>
    private const int UnmodifiedPeriod = 3;

    /// <summary>Choices between a transformation structure and a second document.</summary>
    private const int StructureChoices = 2;

    /// <summary>Corpus seed.</summary>
    private const uint Seed = 66_043;

    /// <summary>Gets the documented SQL failures for invalid documents and oversized results.</summary>
    internal static Type[] Failures { get; } = [typeof(FormatException), typeof(OverflowException)];

    /// <summary>Gets valid JSON and GeoJSON documents.</summary>
    private static string[] Documents { get; } =
    [
        "{\"a\":[1,2,{\"b\":\"x\"}],\"c\":null,\"d\":{\"e\":1.5}}",
        "[1,2.5e3,true,false,null,\"s\\u0041\"]",
        "{\"type\":\"Point\",\"coordinates\":[1,2]}",
        "{\"type\":\"Polygon\",\"coordinates\":[[[0,0],[1,0],[1,1],[0,0]]]}",
    ];

    /// <summary>Gets JSON paths in dotted, quoted, wildcard, reverse-index and pointer forms.</summary>
    private static string[] Paths { get; } = ["$.a[2].b", "$.\"a\"[0]", "$.d.e", "$.a[#-1]", "$.*", "/a/2/b", "$..b"];

    /// <summary>Gets JSON transformation structures.</summary>
    private static string[] Structures { get; } = ["{\"a\":\"INTEGER[]\"}", "{\"a\":\"VARCHAR\",\"d\":{\"e\":\"DOUBLE\"}}", "[\"BIGINT\"]", "{\"c\":\"JSON\"}"];

    /// <summary>Gets well-known text geometries.</summary>
    private static string[] Wkt { get; } = ["POINT (1 2)", "POLYGON ((0 0, 1 0, 1 1, 0 0))", "MULTILINESTRING ((0 0, 1 1), (2 2, 3 3))", "GEOMETRYCOLLECTION (POINT (1 1))"];

    /// <summary>Gets hexadecimal well-known binary geometries.</summary>
    private static string[] Wkb { get; } = ["0101000000000000000000F03F0000000000000040", "0107000000010000000101000000000000000000F03F000000000000F03F"];

    /// <summary>Gets statement templates: {0} document, {1} path, {2} structure or second document, {3} WKT and {4} WKB hex.</summary>
    private static string[] Templates { get; } =
    [
        "SELECT json_extract({0}, {1})",
        "SELECT json_extract_string({0}, {1})",
        "SELECT json_exists({0}, {1})",
        "SELECT json_value({0}, {1})",
        "SELECT json_array_length({0}, {1})",
        "SELECT json_type({0}, {1})",
        "SELECT json_keys({0}, {1})",
        "SELECT json_remove({0}, {1})",
        "SELECT json_set({0}, {1}, 5)",
        "SELECT json_insert({0}, {1}, {2})",
        "SELECT json_transform({0}, {2})",
        "SELECT json_transform_strict({0}, {2})",
        "SELECT json_structure({0})",
        "SELECT json_valid({0})",
        "SELECT json_pretty({0})",
        "SELECT json_contains({0}, {2})",
        "SELECT json_merge_patch({0}, {2})",
        "SELECT * FROM json_each({0})",
        "SELECT * FROM json_tree({0}, {1})",
        "SELECT json_group_structure(j) FROM (VALUES ({0}), ({2})) t(j)",
        "SELECT ST_AsText(ST_GeomFromGeoJSON({0}))",
        "SELECT ST_AsText(ST_GeomFromText({3}))",
        "SELECT ST_Area(ST_GeomFromWKB(unhex({4})))",
    ];

    /// <summary>Creates the deterministic statement corpus.</summary>
    /// <returns>UTF-8 statements.</returns>
    internal static byte[][] Create()
    {
        var mutator = new BoundedMutator(Seed);
        var result = new byte[CaseCount][];
        for (var index = 0; index < result.Length; index++)
        {
            var structure = Pick(mutator, mutator.Next(StructureChoices) == 0 ? Structures : Documents);
            var sql = string.Format(
                CultureInfo.InvariantCulture,
                Templates[index % Templates.Length],
                Pick(mutator, Documents),
                Pick(mutator, Paths),
                structure,
                Pick(mutator, Wkt),
                Pick(mutator, Wkb));
            result[index] = Encoding.UTF8.GetBytes(sql);
        }

        return result;
    }

    /// <summary>Selects a value, mutates it most of the time and quotes it as a SQL string literal.</summary>
    /// <param name="mutator">Mutation source.</param>
    /// <param name="values">Candidate values.</param>
    /// <returns>Quoted SQL literal.</returns>
    private static string Pick(BoundedMutator mutator, string[] values)
    {
        var value = values[mutator.Next(values.Length)];
        if (mutator.Next(UnmodifiedPeriod) != 0)
        {
            value = Encoding.UTF8.GetString(mutator.Mutate(Encoding.UTF8.GetBytes(value)));
        }

        return $"'{value.Replace("'", "''", StringComparison.Ordinal)}'";
    }
}
