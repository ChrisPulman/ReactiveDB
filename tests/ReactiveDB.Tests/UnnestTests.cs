// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests row expansion by UNNEST in SELECT projections.</summary>
public sealed class UnnestTests
{
    /// <summary>Expected test value 2.</summary>
    private const int Two = 2;

    /// <summary>Expected test value 3.</summary>
    private const int Three = 3;

    /// <summary>Expected test value 10.</summary>
    private const int Ten = 10;

    /// <summary>Expected test value 20.</summary>
    private const int Twenty = 20;

    /// <summary>Expected test value 42.</summary>
    private const int Answer = 42;

    /// <summary>Expected test value 13.</summary>
    private const int Thirteen = 13;

    /// <summary>Expected test value 12.</summary>
    private const int Twelve = 12;

    /// <summary>Expands a list into one row per element.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ListProducesRows() =>
        GroupingAssertions.CheckAsync("SELECT unnest([1, 2]) AS v", [[1], [Two]]);

    /// <summary>Recursively expands nested lists.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RecursiveListProducesRows() =>
        GroupingAssertions.CheckAsync("SELECT unnest([[[1], [2]], [[3]]], recursive := true) AS v", [[1], [Two], [Three]]);

    /// <summary>Expands two list levels when a maximum depth is specified.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MaximumDepthExpandsTwoLevels() =>
        GroupingAssertions.CheckAsync("SELECT unnest([[1, 2], [3]], max_depth := 2) AS v", [[1], [Two], [Three]]);

    /// <summary>Aligns multiple lists by position and pads shorter lists with null.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MultipleListsArePadded() =>
        GroupingAssertions.CheckAsync("SELECT unnest([1, 2, 3]) AS a, unnest([10, 20]) AS b", [[1, Ten], [Two, Twenty], [Three, null]]);

    /// <summary>Empty and null lists each produce no rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyAndNullProduceNoRows()
    {
        await GroupingAssertions.CheckAsync("SELECT unnest([]) AS v", []);
        await GroupingAssertions.CheckAsync("SELECT unnest(NULL) AS v", []);
    }

    /// <summary>Pads empty and null lists when another list supplies rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EmptyAndNullListsArePadded() =>
        GroupingAssertions.CheckAsync("SELECT unnest([]) AS a, unnest(NULL) AS b, unnest([1, 2]) AS c", [[null, null, 1], [null, null, Two]]);

    /// <summary>Repeats scalar expressions alongside expanded list elements.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ScalarsRepeatForEachElement() =>
        GroupingAssertions.CheckAsync("SELECT 42 AS n, unnest([1, 2]) AS v", [[Answer, 1], [Answer, Two]]);

    /// <summary>Filters source rows before expanding and sorts and limits expanded rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SourceRowsAreFilteredSortedAndLimited() =>
        GroupingAssertions.CheckAsync(
            "SELECT id AS source_id, unnest([id, id + 10]) AS v FROM (VALUES (1), (2), (3)) t(id) WHERE id > 1 ORDER BY v DESC LIMIT 3",
            [[Three, Thirteen], [Two, Twelve], [Three, Three]]);
}
