// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks SQL variant object aggregation.</summary>
public sealed class SqlVariantGroupObjectTests
{
    /// <summary>Checks global aggregation, including a preserved null value.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Global() =>
        GroupingAssertions.CheckAsync(
            "SELECT array_to_string(variant_keys(o),','), variant_extract_string(o,'$.a'), variant_type(o,'$.b'), variant_exists(o,'$.b') "
            + "FROM (SELECT variant_group_object(k,v) AS o FROM (VALUES ('a',1),('b',NULL)) t(k,v)) s",
            [["a,b", "1", "VARIANT_NULL", true]]);

    /// <summary>Checks that each group builds an independent object.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Grouped() =>
        GroupingAssertions.CheckAsync(
            "SELECT g, array_to_string(variant_keys(o),','), variant_extract_string(o,'$.a') FROM "
            + "(SELECT g, variant_group_object(k,v) AS o FROM (VALUES ('x','a',10),('x','b',20),('y','a',30)) t(g,k,v) GROUP BY g) s ORDER BY g",
            [["x", "a,b", "10"], ["y", "a", "30"]]);

    /// <summary>Checks distinct pairs and filtering before duplicate-key validation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DistinctAndFilter() =>
        GroupingAssertions.CheckAsync(
            "SELECT array_to_string(variant_keys(o),','), variant_extract_string(o,'$.a'), variant_type(o,'$.b') FROM "
            + "(SELECT variant_group_object(DISTINCT k,v) FILTER (WHERE keep) AS o FROM "
            + "(VALUES ('a',1,true),('a',1,true),('b',NULL,true),('a',2,false), (NULL,3,false)) t(k,v,keep)) s",
            [["a,b", "1", "VARIANT_NULL"]]);

    /// <summary>Checks empty input and an empty filtered input return SQL null.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Empty()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT variant_group_object(k,v), variant_group_object(k,v) FILTER (WHERE FALSE) FROM (VALUES ('a',1)) t(k,v) WHERE FALSE",
            [[null, null]]);
        await GroupingAssertions.CheckAsync(
            "SELECT variant_group_object(k,v) FILTER (WHERE FALSE) FROM (VALUES ('a',1)) t(k,v)",
            [[null]]);
    }

    /// <summary>Rejects null and duplicate keys as well as invalid argument counts.</summary>
    /// <param name="sql">Invalid aggregate query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT variant_group_object(NULL,1)")]
    [Arguments("SELECT variant_group_object(k,v) FROM (VALUES ('a',1),('a',2)) t(k,v)")]
    [Arguments("SELECT variant_group_object(DISTINCT k,v) FROM (VALUES ('a',1),('a',2)) t(k,v)")]
    [Arguments("SELECT g, variant_group_object(k,v) FROM (VALUES (1,'a',1),(1,'a',2)) t(g,k,v) GROUP BY g")]
    [Arguments("SELECT variant_group_object()")]
    [Arguments("SELECT variant_group_object('a')")]
    [Arguments("SELECT variant_group_object('a',1,2)")]
    public async Task Invalid(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
