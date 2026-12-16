// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using TUnit.Assertions;
using TUnit.Core;

namespace ReactiveDB.Tests;

/// <summary>Checks analytical operators.</summary>
public class AnalyticsTests
{
    /// <summary>Two rows or values.</summary>
    private const int Two = 2;

    /// <summary>Three rows.</summary>
    private const int Three = 3;

    /// <summary>Checks AggregatesGroupsInEncounterOrder.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task AggregatesGroupsInEncounterOrder()
    {
        var rows = await AnalyticsExtensions.AggregateBy(Rows("a", "B", "A"), static x => x, static _ => 0, static (n, _) => n + 1, StringComparer.OrdinalIgnoreCase).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0]).IsEqualTo(new("a", Two));
        await Assert.That(rows[1].Value).IsEqualTo(1);
        await Assert.That(await AnalyticsExtensions.AggregateBy(Rows<string>(), static x => x, static _ => 0, static (n, _) => n + 1).CountAsync()).IsEqualTo(0);
    }

    /// <summary>Checks ScansAndNumbersPartitions.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task ScansAndNumbersPartitions()
    {
        var scan = await Rows(1, Two, Three).ScanBy(static n => n % Two, static _ => 0, static (sum, n) => sum + n, static (_, sum) => sum).ToArrayAsync();
        await Assert.That(string.Join(",", scan)).IsEqualTo("1,2,4");
        var numbers = await Rows("a", "b", "a").RowNumberBy(static x => x, static (_, n) => n).ToArrayAsync();
        await Assert.That(string.Join(",", numbers)).IsEqualTo("1,1,2");
    }

    /// <summary>Checks RejectsInvalidArguments.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task RejectsInvalidArguments()
    {
        var source = Rows(1);
        await Assert.That(static () => AnalyticsExtensions.AggregateBy<int, int, int>(null!, static x => x, static _ => 0, static (a, b) => a + b)).Throws<ArgumentNullException>();
        await Assert.That(() => source.AggregateBy<int, int, int>(null!, static _ => 0, static (a, b) => a + b)).Throws<ArgumentNullException>();
        await Assert.That(() => source.AggregateBy<int, int, int>(static x => x, null!, static (a, b) => a + b)).Throws<ArgumentNullException>();
        await Assert.That(() => source.AggregateBy(static x => x, static _ => 0, null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => AnalyticsExtensions.ScanBy<int, int, int, int>(null!, static x => x, static _ => 0, static (a, b) => a + b, static (_, n) => n)).Throws<ArgumentNullException>();
        await Assert.That(() => source.ScanBy<int, int, int, int>(null!, static _ => 0, static (a, b) => a + b, static (_, n) => n)).Throws<ArgumentNullException>();
        await Assert.That(() => source.ScanBy<int, int, int, int>(static x => x, null!, static (a, b) => a + b, static (_, n) => n)).Throws<ArgumentNullException>();
        await Assert.That(() => source.ScanBy(static x => x, static _ => 0, null!, static (_, n) => n)).Throws<ArgumentNullException>();
        await Assert.That(() => source.ScanBy<int, int, int, int>(static x => x, static _ => 0, static (a, b) => a + b, null!)).Throws<ArgumentNullException>();
        await Assert.That(() => source.RowNumberBy<int, int, int>(static x => x, null!)).Throws<ArgumentNullException>();
    }

    /// <summary>Checks CancellationStopsBufferedOutput.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task CancellationStopsBufferedOutput()
    {
        using var cancellation = new CancellationTokenSource();
        var query = AnalyticsExtensions.AggregateBy(Rows(1, Two), static x => x, static _ => 0, static (sum, n) => sum + n);
        await using var iterator = query.GetAsyncEnumerator(cancellation.Token);
        await Assert.That(await iterator.MoveNextAsync()).IsTrue();
        await cancellation.CancelAsync();
        await Assert.That(async () => await iterator.MoveNextAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Produces test rows.</summary>
    /// <typeparam name="T">The row type.</typeparam>
    /// <param name="values">The test values.</param>
    /// <returns>The asynchronous rows.</returns>
    private static async IAsyncEnumerable<T> Rows<T>(params T[] values)
    {
        await Task.CompletedTask;
        foreach (var value in values)
        {
            yield return value;
        }
    }
}
