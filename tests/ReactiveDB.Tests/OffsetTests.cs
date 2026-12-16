// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using TUnit.Assertions;
using TUnit.Core;

namespace ReactiveDB.Tests;

/// <summary>Tests offset windows over ordered rows.</summary>
public class OffsetTests
{
    /// <summary>Checks partition isolation, source order, null keys, and boundaries.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task OffsetsRespectPartitions()
    {
        var defaults = await Rows().Lag(static x => x.Key, static x => x.Value).ToArrayAsync();
        var defaultsLead = await Rows().Lead(static x => x.Key, static x => x.Value).ToArrayAsync();
        await Assert.That(Values(defaults)).IsEqualTo("0,0,1,2");
        await Assert.That(Values(defaultsLead)).IsEqualTo("3,4,0,0");
        var lag = await Rows().Lag(static x => x.Key, static x => x.Value, 1, -1).ToArrayAsync();
        var lead = await Rows().Lead(static x => x.Key, static x => x.Value, 1, -1).ToArrayAsync();
        await Assert.That(Values(lag)).IsEqualTo("-1,-1,1,2");
        await Assert.That(Values(lead)).IsEqualTo("3,4,-1,-1");
        await Assert.That(RowValues(lead)).IsEqualTo("1,2,3,4");
        var zero = await Rows().Lag(static x => x.Key, static x => x.Value, 0, -1).ToArrayAsync();
        await Assert.That(Values(zero)).IsEqualTo("1,2,3,4");
        var distant = await Rows().Lead(static x => x.Key, static x => x.Value, int.MaxValue, -1).ToArrayAsync();
        await Assert.That(Values(distant)).IsEqualTo("-1,-1,-1,-1");
    }

    /// <summary>Checks first-row streaming and independent operation and consumer cancellation.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task LagIsLazy()
    {
        using var producer = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var consumed = 0;
        var lag = Rows().Lag(
            static row => row.Key,
            row =>
            {
                consumed++;
                return row.Value;
            },
            int.MaxValue,
            -1,
            producer.Token);
        await using var cursor = lag.GetAsyncEnumerator(consumer.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await Assert.That(consumed).IsEqualTo(1);
        await Assert.That(cursor.Current.Value).IsEqualTo(-1);
        var lead = Rows().Lead(static row => row.Key, static row => row.Value, 1, -1, producer.Token);
        await Assert.That(await lead.AnyAsync(consumer.Token)).IsTrue();
    }

    /// <summary>Checks eager validation.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task InvalidArgumentsThrow()
    {
        IAsyncEnumerable<int> missing = null!;
        await Assert.That(() => missing.Lag(static x => x, static x => x, 1, 0)).Throws<ArgumentNullException>();
        await Assert.That(static () => Rows().Lag((Func<(string? Key, int Value), int>)null!, static x => x.Value, 1, 0)).Throws<ArgumentNullException>();
        await Assert.That(static () => Rows().Lead(static x => x.Key, (Func<(string? Key, int Value), int>)null!, 1, 0)).Throws<ArgumentNullException>();
        await Assert.That(static () => Rows().Lag(static x => x.Key, static x => x.Value, -1, 0)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Checks cancellation from both tokens.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CancellationIsLinked()
    {
        await using (var early = Rows().Lead(static x => x.Key, static x => x.Value, 1, -1).GetAsyncEnumerator())
        {
            await Assert.That(await early.MoveNextAsync()).IsTrue();
        }

        using var first = new CancellationTokenSource();
        using var second = new CancellationTokenSource();
        var query = Rows().Lag(static x => x.Key, static x => x.Value, 1, -1, first.Token);
        var linked = await query.ToArrayAsync(second.Token);
        const int count = 4;
        await Assert.That(linked.Length).IsEqualTo(count);
        await second.CancelAsync();
        await Assert.That(async () => await query.ToArrayAsync(second.Token)).Throws<OperationCanceledException>();
        using var third = new CancellationTokenSource();
        await first.CancelAsync();
        await Assert.That(async () => await query.ToArrayAsync(third.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Formats selected values.</summary>
    /// <param name="rows">The output rows.</param>
    /// <returns>The values.</returns>
    private static string Values(((string? Key, int Value) Row, int Value)[] rows)
    {
        var values = new List<int>();
        foreach (var row in rows)
        {
            values.Add(row.Value);
        }

        return string.Join(",", values);
    }

    /// <summary>Formats row values.</summary>
    /// <param name="rows">The output rows.</param>
    /// <returns>The values.</returns>
    private static string RowValues(((string? Key, int Value) Row, int Value)[] rows)
    {
        var values = new List<int>();
        foreach (var row in rows)
        {
            values.Add(row.Row.Value);
        }

        return string.Join(",", values);
    }

    /// <summary>Creates interleaved rows.</summary>
    /// <returns>The rows.</returns>
    private static async IAsyncEnumerable<(string? Key, int Value)> Rows()
    {
        await Task.CompletedTask;
        yield return (null, 1);
        const int second = 2;
        yield return ("a", second);
        const int third = 3;
        yield return (null, third);
        const int fourth = 4;
        yield return ("a", fourth);
    }
}
