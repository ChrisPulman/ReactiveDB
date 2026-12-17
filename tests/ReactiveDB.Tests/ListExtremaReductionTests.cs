// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks list extrema limits.</summary>
public sealed class ListExtremaReductionTests
{
    /// <summary>Preserves ties and ignores nulls.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Values() => GroupingAssertions.CheckAsync(
            "SELECT array_to_string(list_aggregate([3,NULL,1,3,2], 'max', 3), ','), array_to_string(array_aggregate([3,NULL,1,1], 'min', 9), ','), list_aggregate([], 'min', 1), "
            + " list_aggregate([NULL], 'max', 1), list_aggregate(NULL, 'min', 1)",
            [["3,3,2", "1,1,3", null, null, null]]);

    /// <summary>Rejects invalid limits and excess arguments.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var limit in new[] { "NULL", "'x'", "0", "-1", "1.5", "2147483648", "1,2" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql($"SELECT list_aggregate([1], 'min', {limit})", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
