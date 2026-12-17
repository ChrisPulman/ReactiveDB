// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Ordered map entry conversion.</summary>
public sealed class MapEntriesTests
{
    /// <summary>Expected key.</summary>
    private const int Hundred = 100;

    /// <summary>Expected value.</summary>
    private const int FortyTwo = 42;

    /// <summary>Named entry value.</summary>
    private const int Seven = 7;

    /// <summary>Tuple entry value.</summary>
    private const int Eight = 8;

    /// <summary>Preserves typed ordered keys and null values.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RoundTrip() => GroupingAssertions.CheckAsync(
        "SELECT MAP_ENTRIES(MAP([100,5],[42,NULL]))[1]['key'], MAP_ENTRIES(MAP([100,5],[42,NULL]))[2]['value'], MAP_FROM_ENTRIES(MAP_ENTRIES(MAP([100,5],[42,NULL])))[100],"
        + " CARDINALITY(MAP_FROM_ENTRIES([])), MAP_ENTRIES(NULL), MAP_FROM_ENTRIES(NULL), MAP_FROM_ENTRIES([STRUCT_PACK(k := 'a', v := 7)])['a'], MAP_FROM_ENTRIES([STRUCT_PACK(k := 9,v := 8)])[9]",
        [[Hundred, null, FortyTwo, 0L, null, null, Seven, Eight]]);

    /// <summary>Accepts unnamed tuple entries.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task TupleEntries()
    {
        var reader = SqlMap.Bind<int>("MAP_FROM_ENTRIES", [static _ => new object?[] { new SqlTuple([1, null]) }])!;
        var map = (SqlMap)reader(0)!;
        await Assert.That(map.Count).IsEqualTo(1);
        await Assert.That(map[0].Key).IsEqualTo(1);
        await Assert.That(map[0].Value).IsNull();
    }

    /// <summary>Rejects invalid entry shapes and keys.</summary>
    /// <param name="expression">Invalid expression.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("MAP_ENTRIES()")]
    [Arguments("MAP_FROM_ENTRIES()")]
    [Arguments("MAP_ENTRIES(1)")]
    [Arguments("MAP_FROM_ENTRIES(1)")]
    [Arguments("MAP_FROM_ENTRIES([NULL])")]
    [Arguments("MAP_FROM_ENTRIES([1])")]
    [Arguments("MAP_FROM_ENTRIES([STRUCT_PACK(a := 1)])")]
    [Arguments("MAP_FROM_ENTRIES([STRUCT_PACK(k := NULL, v := 1)])")]
    [Arguments("MAP_FROM_ENTRIES([STRUCT_PACK(k := 1, v := 1),STRUCT_PACK(k := 1, v := 2)])")]
    public async Task Invalid(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression}", CancellationToken.None).SingleAsync()).Throws<FormatException>();
}
