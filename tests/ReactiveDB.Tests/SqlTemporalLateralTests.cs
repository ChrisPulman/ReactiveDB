// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks temporal progressions evaluated against preceding relation rows.</summary>
public sealed class SqlTemporalLateralTests
{
    /// <summary>Identifier of the second input row.</summary>
    private const int SecondInput = 2;

    /// <summary>Second generated row.</summary>
    private const long SecondRow = 2L;

    /// <summary>Third generated row.</summary>
    private const long ThirdRow = 3L;

    /// <summary>Reopens the progression for every date or timestamp bound.</summary>
    /// <param name="type">Endpoint declaration.</param>
    /// <param name="function">Progression function.</param>
    /// <param name="count">Expected number of emitted rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("DATE", "generate_series", 5)]
    [Arguments("TIMESTAMP", "generate_series", 5)]
    [Arguments("DATE", "range", 3)]
    [Arguments("TIMESTAMP", "range", 3)]
    public async Task CorrelatedEndpoints(string type, string function, int count)
    {
        var rows = await new Database().Current.QuerySql(
            $"SELECT t.n,g.i,g.p FROM (VALUES (1,{type} '2024-01-01',{type} '2024-01-02'),(2,{type} '2024-02-01',{type} '2024-02-03')) t(n,a,b) "
            + $"CROSS JOIN {function}(t.a,t.b,INTERVAL 1 DAY) WITH ORDINALITY g(i,p) ORDER BY t.n,g.p",
            CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(count);
        await Assert.That(rows[0]["p"]).IsEqualTo(1L);
        await Assert.That(rows[^1]["p"]).IsEqualTo(function == "range" ? SecondRow : ThirdRow);
        await Assert.That(rows[^1]["n"]).IsEqualTo(SecondInput);
    }

    /// <summary>Preserves null and empty outer inputs and applies join predicates.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LeftJoinNullAndEmpty()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT t.n,g.p FROM (VALUES (1,DATE '2024-01-02'),(2,NULL)) t(n,a) LEFT JOIN LATERAL generate_series(t.a,DATE '2024-01-01',INTERVAL 1 DAY) WITH ORDINALITY g(i,p) ON TRUE ORDER BY t.n",
            [[1, null], [SecondInput, null]]);
        await GroupingAssertions.CheckAsync(
            "SELECT t.n,g.p FROM (VALUES (1,DATE '2024-01-01')) t(n,a) LEFT JOIN generate_series(t.a,DATE '2024-01-02',INTERVAL 1 DAY) WITH ORDINALITY g(i,p) ON FALSE",
            [[1, null]]);
    }

    /// <summary>Reads a descending interval from the outer input and resets ordinality.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CorrelatedNegativeStep() => GroupingAssertions.CheckAsync(
        "SELECT t.n,g.p FROM (VALUES (1,INTERVAL '-1 day'),(2,INTERVAL '-2 days')) t(n,s), generate_series(DATE '2024-01-03',DATE '2024-01-01',t.s) WITH ORDINALITY g(i,p) ORDER BY t.n,g.p",
        [[1, 1L], [1, SecondRow], [1, ThirdRow], [SecondInput, 1L], [SecondInput, SecondRow]]);

    /// <summary>Rejects zero and mixed-sign intervals evaluated from outer rows.</summary>
    /// <param name="step">Invalid interval.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("0 days")]
    [Arguments("1 month -1 day")]
    public async Task InvalidCorrelatedStep(string step) =>
        await Assert.That(async () => await new Database().Current.QuerySql(
            $"SELECT g.i FROM (VALUES (INTERVAL '{step}')) t(s) CROSS JOIN generate_series(DATE '2024-01-01',DATE '2024-01-03',t.s) g(i)",
            CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
