// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Checks that scalar and table repetition remain distinct.</summary>
public sealed class SqlRepeatCompatibilityTests
{
    /// <summary>Uses scalar repetition in the projection of a repeated table value.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ScalarAndTable()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT v, repeat(v, 2), repeat('z', 3) FROM repeat('ab', 2) AS t(v)",
            [["ab", "abab", "zzz"], ["ab", "abab", "zzz"]]);
        await GroupingAssertions.CheckAsync("SELECT repeat('xy', 2)", [["xyxy"]]);
    }

    /// <summary>Preserves repeat_row and scalar calls inside its values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task RepeatRow() => GroupingAssertions.CheckAsync(
            "SELECT column0, repeat(column0, 2) FROM repeat_row(repeat('a', 2), num_rows=2)",
            [["aa", "aaaa"], ["aa", "aaaa"]]);

    /// <summary>Reports the distinct scalar and table signatures in the function catalog.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task Catalog() => GroupingAssertions.CheckAsync(
            "SELECT function_type, parameter_types[1], parameter_types[2], return_type "
            + "FROM reactivedb_functions() WHERE function_name = 'repeat' ORDER BY function_type",
            [["scalar", "VARCHAR", "BIGINT", "VARCHAR"], ["table", "ANY", "BIGINT", "TABLE"]]);
}
