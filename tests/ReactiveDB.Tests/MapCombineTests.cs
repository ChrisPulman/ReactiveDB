// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises map combination and entry membership.</summary>
public sealed class MapCombineTests
{
    /// <summary>Replacement value.</summary>
    private const int LastValue = 9;

    /// <summary>Third value.</summary>
    private const int ThirdValue = 3;

    /// <summary>Checks collision precedence and stable key ordering.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Merge() => GroupingAssertions.CheckAsync(
        "SELECT map_keys(m)[1],map_keys(m)[2],map_keys(m)[3],m['a'],m['b'],m['c'] "
        + "FROM (SELECT map_concat(map(['a','b'],[1,2]),NULL,map(['b','c'],[9,3])) AS m) q",
        [["a", "b", "c", 1, LastValue, ThirdValue]]);

    /// <summary>Checks empty and null operands.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Empty() => GroupingAssertions.CheckAsync(
        "SELECT cardinality(map_concat(NULL,NULL)),cardinality(map_concat(map(),map())),"
        + "map_contains_value(NULL,1),"
        + "map_contains_value(map([1],[2]),NULL),"
        + "map_contains_entry(NULL,1,2),"
        + "map_contains_entry(map([1],[2]),NULL,2)",
        [[null, 0L, null, null, null, false]]);

    /// <summary>Checks present, absent, null and structural values.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Membership() => GroupingAssertions.CheckAsync(
        "SELECT map_contains_value(m,2),"
        + "map_contains_value(m,9),"
        + "map_contains_entry(m,'a',2),"
        + "map_contains_entry(m,'a',9),"
        + "map_contains_entry(m,'missing',2),"
        + "map_contains_entry(m,'b',NULL),"
        + "map_contains_entry(m,'a',NULL),"
        + "map_contains_value(map([1],[[1,2]]),[1,2]),"
        + "map_contains_value(map(),1) "
        + "FROM (SELECT map(['a','b'],[2,NULL]) AS m) q",
        [[true, false, true, false, false, true, false, true, false]]);

    /// <summary>Rejects invalid argument counts and non-map operands.</summary>
    /// <param name="expression">Expression.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("map_concat()")]
    [Arguments("map_concat(map())")]
    [Arguments("map_contains_value(map())")]
    [Arguments("map_contains_value(map(),1,2)")]
    [Arguments("map_contains_entry(map(),1)")]
    [Arguments("map_contains_entry(map(),1,2,3)")]
    [Arguments("map_concat(map(),1)")]
    [Arguments("map_contains_entry(1,1,2)")]
    [Arguments("map_contains_value(1,2)")]
    public async Task Invalid(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression}", CancellationToken.None).SingleAsync()).Throws<FormatException>();
}
