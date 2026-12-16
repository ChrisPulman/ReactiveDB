// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Verifies asynchronous multiset operations.</summary>
public sealed class MultisetTests
{
    /// <summary>Number of input rows.</summary>
    private const int Three = 3;

    /// <summary>Expected intersection.</summary>
    private static readonly string?[] Intersection = [null, "a", "a"];

    /// <summary>Expected difference.</summary>
    private static readonly string?[] Difference = [null, "b", "a"];

    /// <summary>Expected comparer intersection.</summary>
    private static readonly string[] CaseIntersection = ["A"];

    /// <summary>Expected comparer difference.</summary>
    private static readonly string[] CaseDifference = ["a", "b"];

    /// <summary>One row.</summary>
    private static readonly string[] One = ["a"];

    /// <summary>Matches duplicates and nulls and preserves left order.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CountsAndNulls()
    {
        string?[] left = [null, "a", "a", null, "b", "a"];
        string?[] right = ["a", null, "a", "c"];
        var intersection = await Rows(left).IntersectAll(Rows(right)).ToArrayAsync();
        var difference = await Rows(left).ExceptAll(Rows(right)).ToArrayAsync();
        await Assert.That(intersection).IsEquivalentTo(Intersection);
        await Assert.That(difference).IsEquivalentTo(Difference);
        await Assert.That(intersection[0]).IsNull();
        await Assert.That(difference[1]).IsEqualTo("b");
    }

    /// <summary>Uses a custom comparer and handles empty sequences.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ComparerAndEmpty()
    {
        var left = Rows(["A", "a", "b"]);
        var right = Rows(["a"]);
        await Assert.That(await left.IntersectAll(right, StringComparer.OrdinalIgnoreCase).ToArrayAsync()).IsEquivalentTo(CaseIntersection);
        await Assert.That(await left.ExceptAll(right, StringComparer.OrdinalIgnoreCase).ToArrayAsync()).IsEquivalentTo(CaseDifference);
        await Assert.That(await left.IntersectAll(Rows(Array.Empty<string>()), null, CancellationToken.None).CountAsync()).IsEqualTo(0);
        await Assert.That(await left.ExceptAll(Rows(Array.Empty<string>()), null, CancellationToken.None).CountAsync()).IsEqualTo(Three);
    }

    /// <summary>Checks argument validation and linked cancellation.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ValidationAndCancellation()
    {
        IAsyncEnumerable<string> missing = null!;
        var rows = Rows(One);
        await Assert.That(() => missing.IntersectAll(rows)).Throws<ArgumentNullException>();
        await Assert.That(() => rows.IntersectAll(missing)).Throws<ArgumentNullException>();
        await Assert.That(() => missing.ExceptAll(rows)).Throws<ArgumentNullException>();
        await Assert.That(() => rows.ExceptAll(missing)).Throws<ArgumentNullException>();
        using var operation = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var query = Rows(CaseDifference).IntersectAll(Rows(CaseDifference), null, operation.Token);
        await using var cursor = query.GetAsyncEnumerator(consumer.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await consumer.CancelAsync();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Disposes a partially consumed sequence and cancels an operation token.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task EarlyDisposalAndOperationCancellation()
    {
        var rows = Rows(CaseDifference);
        await using (var cursor = rows.ExceptAll(Rows(Array.Empty<string>())).GetAsyncEnumerator())
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        }

        using var operation = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var query = rows.IntersectAll(rows, null, operation.Token);
        await using var reader = query.GetAsyncEnumerator(consumer.Token);
        await Assert.That(await reader.MoveNextAsync()).IsTrue();
        await operation.CancelAsync();
        await Assert.That(async () => await reader.MoveNextAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Enumerates the supplied rows.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="values">Rows to yield.</param>
    /// <param name="cancellationToken">Enumeration cancellation.</param>
    /// <returns>Asynchronous rows.</returns>
    private static async IAsyncEnumerable<T> Rows<T>(IEnumerable<T> values, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await Task.CompletedTask;
        foreach (var value in values)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return value;
        }
    }
}
