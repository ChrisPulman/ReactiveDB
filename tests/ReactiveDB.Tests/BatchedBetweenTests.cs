// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ordered vector filtering against scalar predicates.</summary>
public sealed class BatchedBetweenTests
{
    /// <summary>Vector lanes and scalar tails agree for all selectivities.</summary>
    /// <param name="minimum">Lower bound.</param>
    /// <param name="maximum">Upper bound.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(int.MinValue, int.MaxValue)]
    [Arguments(100, 200)]
    [Arguments(-3, 3)]
    [Arguments(0, 0)]
    public async Task Differential(int minimum, int maximum)
    {
        const int start = -17;
        const int length = 37;
        var input = new int[length];
        for (var index = 0; index < input.Length; index++)
        {
            input[index] = start + index;
        }

        ReadOnlyMemory<int>[] batches = [ReadOnlyMemory<int>.Empty, input, input.AsMemory(0, 1)];
        var actual = await batches.ToAsyncEnumerable().WhereBetween(minimum, maximum, CancellationToken.None).ToArrayAsync();
        for (var index = 0; index < batches.Length; index++)
        {
            var expected = new List<int>();
            foreach (var value in batches[index].Span)
            {
                if (value >= minimum && value <= maximum)
                {
                    expected.Add(value);
                }
            }

            await Assert.That(actual[index].ToArray()).IsEquivalentTo(expected.ToArray());
        }

        var retained = actual[1].ToArray();
        Array.Fill(input, int.MaxValue);
        await Assert.That(actual[1].ToArray()).IsEquivalentTo(retained);
    }

    /// <summary>Early disposal releases the source enumerator.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EarlyDisposal()
    {
        ReadOnlyMemory<int>[] batches = [new[] { 0 }, new[] { 1 }];
        await using var iterator = AsyncBatches(batches).WhereBetween(0, 1, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(await iterator.MoveNextAsync()).IsTrue();
        await Assert.That(static async () => await FailingBatches().WhereBetween(0, 1, CancellationToken.None).ToArrayAsync()).Throws<InvalidOperationException>();
    }

    /// <summary>Arguments and cancellation fail predictably.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Validation()
    {
        IAsyncEnumerable<ReadOnlyMemory<int>> source = null!;
        await Assert.That(() => source.WhereBetween(0, 1, CancellationToken.None)).Throws<ArgumentNullException>();
        source = AsyncEnumerable.Empty<ReadOnlyMemory<int>>();
        using var first = new CancellationTokenSource();
        using var second = new CancellationTokenSource();
        await using var linked = source.WhereBetween(0, 1, first.Token).GetAsyncEnumerator(second.Token);
        await Assert.That(await linked.MoveNextAsync()).IsFalse();
        await Assert.That(() => source.WhereBetween(1, 0, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(async () => await source.WhereBetween(0, 1, new(true)).ToArrayAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Exercises asynchronous source disposal.</summary>
    /// <param name="batches">Source batches.</param>
    /// <returns>Asynchronous batches.</returns>
    private static async IAsyncEnumerable<ReadOnlyMemory<int>> AsyncBatches(ReadOnlyMemory<int>[] batches)
    {
        try
        {
            foreach (var batch in batches)
            {
                yield return batch;
            }
        }
        finally
        {
            await Task.Yield();
        }
    }

    /// <summary>Exercises failure disposal.</summary>
    /// <returns>A failing source.</returns>
    /// <exception cref="InvalidOperationException">The source fails.</exception>
    private static async IAsyncEnumerable<ReadOnlyMemory<int>> FailingBatches()
    {
        await Task.Yield();
        yield return new int[1];
        throw new InvalidOperationException();
    }
}
