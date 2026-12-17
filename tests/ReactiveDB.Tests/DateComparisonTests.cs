// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks date promotion in predicates, joins and grouping keys.</summary>
public sealed class DateComparisonTests
{
    /// <summary>Checks midnight equality and ordering in both directions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Predicates() => GroupingAssertions.CheckAsync(
        "SELECT DATE '2026-01-01' = TIMESTAMP '2026-01-01 00:00:00', "
        + "TIMESTAMP '2026-01-01 12:00:00' > DATE '2026-01-01', "
        + "DATE '2026-01-01' < TIMESTAMP '2026-01-01 12:00:00'", [[true, true, true]]);

    /// <summary>Checks normalized equality and hashes for join and grouping keys.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Keys()
    {
        const int year = 2026;
        object date = new DateOnly(year, 1, 1);
        object midnight = new DateTime(year, 1, 1, 0, 0, 0, DateTimeKind.Unspecified);
        await Assert.That(SqlJoinKeys.Equal(date, midnight)).IsTrue();
        await Assert.That(SqlJoinKeys.Equal(midnight, date)).IsTrue();
        await Assert.That(SqlJoinKeys.Hash(date)).IsEqualTo(SqlJoinKeys.Hash(midnight));
        await Assert.That(SqlKeyComparer.Instance.Equals([date], [midnight])).IsTrue();
        await Assert.That(SqlKeyComparer.Instance.GetHashCode([date])).IsEqualTo(SqlKeyComparer.Instance.GetHashCode([midnight]));
    }
}
