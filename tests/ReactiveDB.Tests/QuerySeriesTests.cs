// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks temporal nonprogress rejection and correlated ordinality across asynchronous suspension.</summary>
public sealed class QuerySeriesTests
{
    /// <summary>Inner series size spanning multiple execution batches.</summary>
    private const int InnerCount = 4099;

    /// <summary>Independent outer occurrences.</summary>
    private const int OuterCount = 2;

    /// <summary>Submicrosecond intervals that round to zero must not start an infinite progression.</summary>
    /// <param name="function">Series form.</param>
    /// <param name="step">Zero effective interval.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("range", "INTERVAL 0 MICROSECOND")]
    [Arguments("generate_series", "INTERVAL 0 MICROSECOND")]
    [Arguments("range", "INTERVAL '0.0000001 seconds'")]
    [Arguments("generate_series", "INTERVAL '-0.0000001 seconds'")]
    public async Task TemporalZeroEffectiveAdvancementIsRejected(string function, string step)
    {
        var sql = $"SELECT * FROM {function}(TIMESTAMP '2024-01-01', TIMESTAMP '2024-01-02', {step})";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Each correlated scan restarts ordinality even when consumers suspend between rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CorrelatedOrdinalityRestartsAcrossSuspensionAndBatches()
    {
        var sql = $"SELECT t.id, g.i, g.p FROM (VALUES (1,{InnerCount}), (2,{InnerCount})) t(id,n) CROSS JOIN range(t.n) WITH ORDINALITY g(i,p)";
        var counts = new int[OuterCount];
        await foreach (var row in new Database().Current.QuerySql(sql, CancellationToken.None))
        {
            await Task.Yield();
            var index = (int)row["id"]! - 1;
            await Assert.That(row["i"]).IsEqualTo((long)counts[index]);
            await Assert.That(row["p"]).IsEqualTo((long)counts[index] + 1);
            counts[index]++;
        }

        await Assert.That(counts[0]).IsEqualTo(InnerCount);
        await Assert.That(counts[1]).IsEqualTo(InnerCount);
    }

    /// <summary>Filtering keeps original source ordinals while each outer occurrence starts at one.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CorrelatedOrdinalityPrecedesResidualFilter()
    {
        const int two = 2;
        await GroupingAssertions.CheckAsync(
            "SELECT t.id, g.i, g.p FROM (VALUES (1,3),(2,3)) t(id,n) CROSS JOIN range(t.n) WITH ORDINALITY g(i,p) WHERE g.i = 1 ORDER BY t.id",
            [[1, 1L, (long)two], [two, 1L, (long)two]]);
    }
}
