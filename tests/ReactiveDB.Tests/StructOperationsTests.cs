// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ordered struct inspection.</summary>
public sealed class StructOperationsTests
{
    /// <summary>Second position.</summary>
    private const int Second = 2;

    /// <summary>Preserves types, order and null search semantics.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Inspect() => GroupingAssertions.CheckAsync(
        "SELECT struct_keys(struct_pack(a := 1, b := 'x'))[2], struct_values(struct_pack(a := 1, b := 'x'))[2], "
        + "struct_contains(struct_pack(a := 1,b := 'x'), 'x'), struct_contains(struct_pack(a := 1,b := 3), 2), struct_position(struct_pack(a := 1,b := NULL),NULL), "
        + "struct_position(struct_pack(a := 1,b := 3),2), struct_indexof(struct_pack(a := 1,b := 3),1), struct_contains(struct_pack(a := 1,b := 3),NULL), "
        + "struct_values(NULL), struct_keys(NULL), struct_position(NULL,1), "
        + "struct_values(struct_values(struct_pack(a := 1,b := 2)))[1]",
        [["b", "x", true, false, Second, null, 1, null, null, null, null, 1]]);

    /// <summary>Rejects invalid arguments and containers.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var sql in new[]
        {
            "SELECT struct_keys()", "SELECT struct_values(1,2)", "SELECT struct_contains(1)",
            "SELECT struct_position(1,2,3)", "SELECT struct_keys(struct_values(struct_pack(a := 1,b := 2)))", "SELECT struct_values(1)",
            "SELECT struct_contains(1,2)",
        })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
        }
    }

    /// <summary>Searches tuples directly in order.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TupleSearch() => GroupingAssertions.CheckAsync(
        "SELECT struct_position(struct_values(struct_pack(a := 1,b := 2)),2), "
        + "struct_contains(struct_values(struct_pack(a := 1,b := 2)),3)", [[Second, false]]);
}
