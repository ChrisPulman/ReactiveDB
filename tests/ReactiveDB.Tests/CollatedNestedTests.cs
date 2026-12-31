// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that values inside lists, structs and derived columns keep their collation or reject its use.</summary>
public sealed class CollatedNestedTests
{
    /// <summary>Diagnostic of a comparison between nested values that contain a collated value.</summary>
    private const string Nested = "COLLATE requires text operands. A list, struct or map that contains a collated value cannot be compared, grouped or sorted.";

    /// <summary>List searches use the collation of the list or the needle, and derived tables, lambdas and expansions carry it.</summary>
    /// <param name="sql">Collated statement.</param>
    /// <param name="expected">Rendered result.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("SELECT list_contains(['a'], 'A' COLLATE nocase), list_has(['a' COLLATE nocase], 'A'), array_contains(['a'], 'A')", "True, True, False")]
    [Arguments("SELECT list_position(['b', 'a'], 'A' COLLATE nocase), list_indexof(['a'], 'b' COLLATE nocase), array_position(['a', NULL], NULL COLLATE nocase)", "2, NULL, 2")]
    [Arguments("SELECT list_has_any(['a', 'b'], ['x', 'B' COLLATE nocase]), list_has_any(['a'], ['x' COLLATE nocase, NULL])", "True, False")]
    [Arguments("SELECT list_has_all(['a', 'b'], ['A' COLLATE nocase, 'B']), list_has_all(['a'], ['A' COLLATE nocase, 'x'])", "True, False")]
    [Arguments("SELECT list_contains(NULL, 'a' COLLATE nocase), list_contains(['a'], NULL COLLATE nocase), list_position(NULL, 'a' COLLATE nocase)", "NULL, NULL, NULL")]
    [Arguments("SELECT list_has_any(NULL, ['a' COLLATE nocase]), list_has_all(['a' COLLATE nocase], NULL)", "NULL, NULL")]
    [Arguments("SELECT typeof(list_position(['a'], 'A' COLLATE nocase)), typeof(list_contains(['a'], 'A' COLLATE nocase))", "INTEGER, BOOLEAN")]
    [Arguments("SELECT col0 = 'A', col1 FROM (VALUES ('a' COLLATE nocase, 1), ('A', 2)) t", "True, 1; True, 2")]
    [Arguments("SELECT x[1] = 'A' FROM (VALUES (['a' COLLATE nocase])) t(x)", "True")]
    [Arguments("SELECT x, count(*) FROM (VALUES ('a'), ('A' COLLATE nocase)) t(x) GROUP BY x", "a, 2")]
    [Arguments("SELECT u = 'A' FROM (SELECT unnest(['a' COLLATE nocase, 'b']) AS u) t", "True; False")]
    [Arguments("SELECT DISTINCT unnest(['a' COLLATE nocase, 'A'])", "a")]
    [Arguments("SELECT unnest(['b' COLLATE nocase, 'A']) AS u ORDER BY u", "A; b")]
    [Arguments("SELECT u = 'A' FROM (SELECT unnest([['a' COLLATE nocase]], recursive := true) AS u) t", "True")]
    [Arguments("SELECT u[1] = 'A' FROM (SELECT unnest([[['a' COLLATE nocase]]], max_depth := 2) AS u) t", "True")]
    [Arguments("SELECT u = 'A' FROM unnest(['a' COLLATE nocase]) t(u)", "True")]
    [Arguments("SELECT k = 'A', v FROM (SELECT k, unnest([1, 2]) AS v FROM (SELECT 'a' COLLATE nocase AS k) t) q", "True, 1; True, 2")]
    [Arguments("SELECT list_transform(['a' COLLATE nocase], x -> x = 'A'), list_transform(['a' COLLATE nocase, 'b'], (x, i) -> i)", "[True], [1, 2]")]
    [Arguments("SELECT list_reduce(['a' COLLATE nocase, 'b'], (x, y) -> CASE WHEN x = 'A' THEN 'yes' ELSE 'no' END)", "yes")]
    [Arguments("SELECT ['a' COLLATE nocase] UNION ALL SELECT ['A']", "[a]; [A]")]
    [Arguments("SELECT ['a' COLLATE binary] = ['a'], {'k': 'a' COLLATE binary} = {'k': 'a'}, row('a' COLLATE binary) = row('a')", "True, True, True")]
    [Arguments("SELECT DISTINCT {'k': 'a' COLLATE binary}", "{k: a}")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task NestedValuesUseCollation(string sql, string expected) => CollationAssertions.CheckAsync(sql, expected);

    /// <summary>Elements, fields and derived columns keep the collation of the value they return.</summary>
    /// <param name="expression">Expression equal to 'A' only without regard to case.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("(['a' COLLATE nocase])[1]")]
    [Arguments("list_extract(['a' COLLATE nocase], 1)")]
    [Arguments("list_first(['a' COLLATE nocase])")]
    [Arguments("list_any_value([NULL, 'a' COLLATE nocase])")]
    [Arguments("flatten([['a' COLLATE nocase]])[1]")]
    [Arguments("(['a' COLLATE nocase, 'b'])[1:1][1]")]
    [Arguments("(['a' COLLATE nocase, 'b'])[1:-:1][1]")]
    [Arguments("list_slice(['a' COLLATE nocase], 1, 1)[1]")]
    [Arguments("list_append(['a'], 'b' COLLATE nocase)[1]")]
    [Arguments("list_append(['a' COLLATE nocase], 'b')[1]")]
    [Arguments("list_prepend('b' COLLATE nocase, ['a'])[2]")]
    [Arguments("list_concat(['a'], ['b' COLLATE nocase])[1]")]
    [Arguments("list_reverse(['a' COLLATE nocase])[1]")]
    [Arguments("list_list(['a' COLLATE nocase])[1]")]
    [Arguments("list_filter(['a' COLLATE nocase], x -> x = 'A')[1]")]
    [Arguments("{'k': 'a' COLLATE nocase}.k")]
    [Arguments("struct_pack(k := 'a' COLLATE nocase).k")]
    [Arguments("(SELECT 'a' COLLATE nocase)")]
    [Arguments("(SELECT min(x) FROM (VALUES ('a' COLLATE nocase)) t(x))")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ReturnedValueKeepsCollation(string expression) => CollationAssertions.CheckAsync($"SELECT {expression} = 'A', {expression}", "True, a");

    /// <summary>Nested values cannot be compared, grouped or sorted by a collation of a part.</summary>
    /// <param name="sql">Rejected statement.</param>
    /// <param name="message">Exact diagnostic.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("SELECT ['a' COLLATE nocase] = ['A']", Nested)]
    [Arguments("SELECT {'k': 'a' COLLATE nocase} = {'k': 'A'}", Nested)]
    [Arguments("SELECT row('a' COLLATE nocase, 1) = row('A', 1)", Nested)]
    [Arguments("SELECT union_value(k := 'a' COLLATE nocase) = union_value(k := 'A')", Nested)]
    [Arguments("SELECT ['a' COLLATE nocase] IN (SELECT ['A'])", Nested)]
    [Arguments("SELECT DISTINCT ['a' COLLATE nocase]", Nested)]
    [Arguments("SELECT x, count(*) FROM (SELECT ['a' COLLATE nocase] AS x) t GROUP BY x", Nested)]
    [Arguments("SELECT x FROM (SELECT ['a' COLLATE nocase] AS x) t ORDER BY x", Nested)]
    [Arguments("SELECT min(['a' COLLATE nocase]) FROM (VALUES (1), (2)) t(x)", Nested)]
    [Arguments("SELECT ['a' COLLATE nocase] UNION SELECT ['A']", Nested)]
    [Arguments("SELECT hash(['a' COLLATE nocase])", Nested)]
    [Arguments("SELECT {'k': 'a' COLLATE nocase} UNION ALL SELECT {'k': 'A'}", "A set operation cannot combine structs with a collated field. Apply COLLATE to the selected field instead.")]
    [Arguments("SELECT CASE WHEN true THEN {'k': 'a' COLLATE nocase} ELSE {'k': 'b'} END", "A conditional struct cannot have a collated field. Apply COLLATE to the selected field instead.")]
    [Arguments("SELECT x FROM (VALUES ('a' COLLATE nocase), ('b' COLLATE noaccent)) t(x)", "Conflicting collations.")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RejectsNestedComparisons(string sql, string message) => CollationAssertions.RejectAsync(sql, message);

    /// <summary>List, map and struct operations without a collated meaning name the collation.</summary>
    /// <param name="call">Expression with a collated operand.</param>
    /// <param name="name">Operation named by the diagnostic.</param>
    /// <param name="collation">Collation named by the diagnostic.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("list_sort(['a' COLLATE nocase])", "LIST_SORT", "nocase[]")]
    [Arguments("list_distinct(['a' COLLATE nocase])", "LIST_DISTINCT", "nocase[]")]
    [Arguments("list_unique(['a' COLLATE nocase])", "LIST_UNIQUE", "nocase[]")]
    [Arguments("list_intersect(['a' COLLATE nocase], ['A'])", "LIST_INTERSECT", "nocase[]")]
    [Arguments("list_min(['a' COLLATE nocase])", "LIST_MIN", "nocase[]")]
    [Arguments("list_aggregate(['a' COLLATE nocase], 'min')", "LIST_AGGREGATE", "nocase[]")]
    [Arguments("[x = 'A' for x in ['a' COLLATE nocase]]", "A list comprehension", "nocase[]")]
    [Arguments("map(['a' COLLATE nocase], [1])", "MAP", "nocase[]")]
    [Arguments("map_contains(map(['a'], [1]), 'A' COLLATE nocase)", "MAP_CONTAINS", "nocase")]
    [Arguments("map(['a'], [1])['A' COLLATE nocase]", "A subscript", "nocase")]
    [Arguments("struct_extract({'k': 'a' COLLATE nocase}, 'k')", "STRUCT_EXTRACT", "struct field")]
    [Arguments("({'k': 'a' COLLATE nocase})['k']", "A subscript", "struct field")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RejectsNestedOperations(string call, string name, string collation) =>
        CollationAssertions.RejectAsync($"SELECT {call}", $"{name} does not support the {collation} collation. Use COLLATE binary to compare the original text.");
}
