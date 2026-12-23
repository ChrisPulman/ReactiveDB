// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks multidimensional subscript generators in SELECT projections.</summary>
public sealed class ListDimensionsProjectionTests
{
    /// <summary>Second integer value.</summary>
    private const int Two = 2;

    /// <summary>Third integer value.</summary>
    private const int Three = 3;

    /// <summary>Fourth integer value.</summary>
    private const int Four = 4;

    /// <summary>Second subscript.</summary>
    private const long Second = 2L;

    /// <summary>Third subscript.</summary>
    private const long Third = 3L;

    /// <summary>Positions on an inner dimension outlast a shorter unnest and pad it with null.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TwoDimensionalZip() => GroupingAssertions.CheckAsync(
        "SELECT generate_subscripts([[1,2,3],[4,5,6]], 2) AS position, unnest([1,2]) AS value",
        [[1L, 1], [Second, Two], [Third, null]]);

    /// <summary>Projection arithmetic is applied to positions while a longer unnest pads them with null.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ThreeDimensionalZip() => GroupingAssertions.CheckAsync(
        "SELECT generate_subscripts([[[1,2],[3,4],[5,6]],[[7,8],[9,10],[11,12]]], 3) + 1 AS position, unnest([1,2,3,4]) AS value",
        [[Second, 1], [Third, Two], [null, Three], [null, Four]]);

    /// <summary>A dimension expression is evaluated per source row and each generated sequence starts at one.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DynamicDimension() => GroupingAssertions.CheckAsync(
        "SELECT id, dim, generate_subscripts([[[1,2],[3,4],[5,6]],[[7,8],[9,10],[11,12]]], dim) AS position, unnest([1]) AS value "
        + "FROM (VALUES (1,1),(2,2),(3,3)) t(id,dim)",
        [
            [1, 1, 1L, 1], [1, 1, Second, null],
            [Two, Two, 1L, 1], [Two, Two, Second, null], [Two, Two, Third, null],
            [Three, Three, 1L, 1], [Three, Three, Second, null],
        ]);
}
