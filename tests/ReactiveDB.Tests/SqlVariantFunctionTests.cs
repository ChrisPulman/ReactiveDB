// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks SQL projection behavior for variant inspection and navigation.</summary>
public sealed class SqlVariantFunctionTests
{
    /// <summary>The number of elements in the sample array.</summary>
    private const long SampleArrayLength = 2;

    /// <summary>Checks detailed types, categories, and SQL null propagation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Types() =>
        GroupingAssertions.CheckAsync(
            "SELECT variant_typeof(CAST([1,2,3] AS VARIANT)), variant_type(CAST([1,2] AS VARIANT)), variant_type(CAST('hello' AS VARIANT)), "
            + "variant_typeof(CAST(NULL AS VARIANT)), variant_type(CAST(NULL AS VARIANT))",
            [["ARRAY(3)", "ARRAY", "VARCHAR", null, null]]);

    /// <summary>Checks sorted object keys and scalar fallback behavior.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Keys() =>
        GroupingAssertions.CheckAsync(
            "SELECT array_to_string(variant_keys(v),','), array_to_string(variant_keys(v,'$.child'),','), array_length(variant_keys(v,'$.missing')), "
            + "array_length(variant_keys(CAST(1 AS VARIANT))) FROM (SELECT CAST(struct_pack(z := 1, child := struct_pack(b := 2,a := 1)) AS VARIANT) AS v) t",
            [["child,z", "a,b", null, 0]]);

    /// <summary>Checks direct fields and one-based positive and negative array extraction.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Extract() =>
        GroupingAssertions.CheckAsync(
            "SELECT variant_extract_string(variant_extract(v,'child'),'$.name'), variant_extract_string(variant_extract(CAST(['first','last'] AS "
            + "VARIANT),1),''), variant_extract_string(variant_extract(CAST(['first','last'] AS VARIANT),-1),''), variant_extract(v,'missing') FROM (SELECT "
            + "CAST(struct_pack(child := struct_pack(name := 'value')) AS VARIANT) AS v) t",
            [["value", "first", "last", null]]);

    /// <summary>Checks nested null, missing paths, array length and path existence.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Paths() =>
        GroupingAssertions.CheckAsync(
            "SELECT variant_extract_string(v,'$.items[0]'), variant_extract_string(v,'/items/1'), variant_extract_string(v,'$.empty'), "
            + "variant_extract_string(v,'$.absent'), variant_type(v,'$.empty'), variant_array_length(v,'$.items'), variant_array_length(v,'$.empty'), "
            + "variant_exists(v,'$.empty'), variant_exists(v,'$.absent') FROM (SELECT CAST(struct_pack(items := ['a','b'], empty := NULL) AS VARIANT) AS v) t",
            [["a", "b", null, null, "VARIANT_NULL", SampleArrayLength, 0L, true, false]]);

    /// <summary>Checks that path lists retain input order and missing-path results.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task VectorPaths() =>
        GroupingAssertions.CheckAsync(
            "SELECT array_to_string(variant_type(v,['$.items','$.name']),','), array_to_string(variant_extract_string(v,['$.name','$.items[0]']),','), "
            + "array_to_string(variant_array_length(v,['$.items','$.name']),','), array_to_string(variant_exists(v,['$.name','$.missing']),',') FROM (SELECT "
            + "CAST(struct_pack(items := ['a','b'], name := 'value') AS VARIANT) AS v) t",
            [["ARRAY,VARCHAR", "value,a", "2,0", "True,False"]]);

    /// <summary>Rejects invalid argument counts and zero-based direct extraction.</summary>
    /// <param name="sql">Malformed SQL statement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT variant_typeof()")]
    [Arguments("SELECT variant_typeof(1,2)")]
    [Arguments("SELECT variant_type()")]
    [Arguments("SELECT variant_type(1,2,3)")]
    [Arguments("SELECT variant_keys()")]
    [Arguments("SELECT variant_keys(1,2,3)")]
    [Arguments("SELECT variant_array_length()")]
    [Arguments("SELECT variant_array_length(1,2,3)")]
    [Arguments("SELECT variant_contains(1)")]
    [Arguments("SELECT variant_extract(1)")]
    [Arguments("SELECT variant_extract(1,2,3)")]
    [Arguments("SELECT variant_extract_string(1)")]
    [Arguments("SELECT variant_extract_string(1,2,3)")]
    [Arguments("SELECT variant_exists(1)")]
    [Arguments("SELECT variant_exists(1,2,3)")]
    [Arguments("SELECT variant_extract(CAST([1] AS VARIANT),0)")]
    public async Task Invalid(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
