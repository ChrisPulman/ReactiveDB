// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Exercises lazy repeated scalar table scans.</summary>
public sealed class SqlRepeatTableTests
{
    /// <summary>Default value label.</summary>
    private const string Column = "repeat";

    /// <summary>Second one-based source position.</summary>
    private const long Second = 2;

    /// <summary>Preserves the scalar value and runtime type in every copy.</summary>
    /// <param name="expression">Typed scalar expression.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("CAST(7 AS BIGINT)")]
    [Arguments("CAST(1.25 AS DECIMAL(8,2))")]
    [Arguments("true")]
    [Arguments("'repeat(value,count)'")]
    [Arguments("DATE '2026-01-02'")]
    [Arguments("TIMESTAMP '2026-01-02 03:04:05'")]
    public async Task TypedValues(string expression)
    {
        var snapshot = new Database().Current;
        var expected = await snapshot.QuerySql($"SELECT {expression} AS v", CancellationToken.None).SingleAsync();
        var rows = await snapshot.QuerySql($"SELECT repeat FROM repeat({expression}, 2)", CancellationToken.None).ToArrayAsync();
        const int copies = 2;
        await Assert.That(rows.Length).IsEqualTo(copies);
        foreach (var row in rows)
        {
            await Assert.That(row[Column]).IsEqualTo(expected["v"]);
            await Assert.That(row[Column]!.GetType()).IsEqualTo(expected["v"]!.GetType());
        }
    }

    /// <summary>Retains null values and treats absent counts as empty scans.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task NullAndEmptyScans()
    {
        await GroupingAssertions.CheckAsync("SELECT * FROM repeat(NULL, 2)", [[null], [null]]);
        await GroupingAssertions.CheckAsync("SELECT * FROM repeat('x', NULL)", []);
        await GroupingAssertions.CheckAsync("SELECT * FROM repeat('x', 0)", []);
    }

    /// <summary>Supports default, partial and complete ordinal aliases.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task OrdinalityAliases()
    {
        await GroupingAssertions.CheckAsync("SELECT repeat, ordinality FROM repeat('x', 2) WITH ORDINALITY", [["x", 1L], ["x", Second]]);
        await GroupingAssertions.CheckAsync("SELECT r.v, r.ordinality FROM repeat('x', 2) WITH ORDINALITY r(v)", [["x", 1L], ["x", Second]]);
        await GroupingAssertions.CheckAsync("SELECT r.v, r.p FROM repeat('x', 2) WITH ORDINALITY AS r(v,p) ORDER BY r.p DESC", [["x", Second], ["x", 1L]]);
    }

    /// <summary>Consumes a bounded prefix without allocating the requested count.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task HugeCountLimit()
    {
        const int seconds = TestHangGuard.Seconds;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
        await GroupingAssertions.CheckAsync("SELECT r.v, r.p FROM repeat('x', 9223372036854775807) WITH ORDINALITY r(v,p) LIMIT 2", [["x", 1L], ["x", Second]], timeout.Token);
    }

    /// <summary>Evaluates a volatile value once for the scan.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CapturesUuidOnce()
    {
        var rows = await new Database().Current.QuerySql("SELECT * FROM repeat(uuid(), 2)", CancellationToken.None).ToArrayAsync();
        const int copies = 2;
        await Assert.That(rows.Length).IsEqualTo(copies);
        await Assert.That(rows[0][Column]).IsNotNull();
        await Assert.That(rows[0][Column]).IsEqualTo(rows[1][Column]);
    }

    /// <summary>Rejects invalid counts and argument counts.</summary>
    /// <param name="arguments">Invalid call arguments.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("")]
    [Arguments("1")]
    [Arguments("1, 2, 3")]
    [Arguments("1, -1")]
    [Arguments("1, 1.5")]
    [Arguments("1, '2'")]
    [Arguments("1, 9223372036854775808")]
    public async Task InvalidArguments(string arguments) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT * FROM repeat({arguments})", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();

    /// <summary>Observes both statement and consumer cancellation after yielding.</summary>
    /// <param name="cancelStatement">Whether to cancel the statement token.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task MidScanCancellation(bool cancelStatement)
    {
        using var statement = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var rows = new Database().Current.QuerySql("SELECT * FROM repeat(1, 9223372036854775807)", statement.Token);
        await using var cursor = rows.GetAsyncEnumerator(consumer.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await (cancelStatement ? statement : consumer).CancelAsync();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Supports the direct right operand with numeric join comparison.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task DirectRightJoin() => GroupingAssertions.CheckAsync(
        "SELECT a.i, r.v FROM range(3) a(i) JOIN repeat(1, 2) r(v) ON a.i=r.v",
        [[1L, 1], [1L, 1]]);
}
