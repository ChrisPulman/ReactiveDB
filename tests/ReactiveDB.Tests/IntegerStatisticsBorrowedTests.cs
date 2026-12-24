// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks asynchronous integer statistics consume borrowed batches before requesting another move.</summary>
public sealed class IntegerStatisticsBorrowedTests
{
    /// <summary>Number of observations.</summary>
    private const int Count = 3;

    /// <summary>Expected sum.</summary>
    private const int Sum = 6;

    /// <summary>Expected sum of squares.</summary>
    private const int Squares = 14;

    /// <summary>Expected sum of regression products.</summary>
    private const int Products = 34;

    /// <summary>All asynchronous overloads aggregate reused buffers with empty batches and a partial tail.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReusedBuffersAreConsumedBeforeNextMove()
    {
        var memory = await Memories().MeasureIntegersAsync(CancellationToken.None);
        var batches = await Batches().MeasureIntegersAsync(CancellationToken.None);
        await Assert.That(memory.Count).IsEqualTo((long)Count);
        await Assert.That(memory.Sum).IsEqualTo((Int128)Sum);
        await Assert.That(memory.SumSquares).IsEqualTo((Int128)Squares);
        await Assert.That(batches).IsEqualTo(memory);
        var regression = await Pairs().RegressIntegersAsync(CancellationToken.None);
        await Assert.That(regression.Count).IsEqualTo((long)Count);
        await Assert.That(regression.SumProducts).IsEqualTo((Int128)Products);
        await Assert.That(regression.X).IsEqualTo(memory);
        const double slope = 2;
        await Assert.That(regression.Slope).IsEqualTo(slope);
        await Assert.That(regression.Intercept).IsEqualTo(1D);
    }

    /// <summary>Empty asynchronous inputs produce empty aggregates without retaining source data.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyInputsReturnEmptyStatistics()
    {
        var memory = await AsyncEnumerable.Empty<ReadOnlyMemory<int>>().MeasureIntegersAsync(CancellationToken.None);
        var batches = await AsyncEnumerable.Empty<IntegerBatch>().MeasureIntegersAsync(CancellationToken.None);
        var pairs = await AsyncEnumerable.Empty<(IntegerBatch X, IntegerBatch Y)>().RegressIntegersAsync(CancellationToken.None);
        await Assert.That(memory.Count).IsEqualTo(0L);
        await Assert.That(batches.Count).IsEqualTo(0L);
        await Assert.That(pairs.Count).IsEqualTo(0L);
        await Assert.That(memory.Mean).IsNull();
        await Assert.That(batches.PopulationVariance).IsNull();
        await Assert.That(pairs.Slope).IsNull();
    }

    /// <summary>Yields reused two-element memory followed by a partial final batch.</summary>
    /// <returns>Borrowed memory batches.</returns>
    private static async IAsyncEnumerable<ReadOnlyMemory<int>> Memories()
    {
        const int width = 2;
        var buffer = new int[width];
        yield return ReadOnlyMemory<int>.Empty;
        buffer[0] = 1;
        buffer[1] = width;
        await Task.Yield();
        yield return buffer;
        buffer[0] = Count;
        buffer[1] = int.MaxValue;
        yield return buffer.AsMemory(0, 1);
        Array.Fill(buffer, int.MinValue);
    }

    /// <summary>Wraps the same borrowed memory source in integer batches.</summary>
    /// <returns>Borrowed integer batches.</returns>
    private static async IAsyncEnumerable<IntegerBatch> Batches()
    {
        await foreach (var memory in Memories())
        {
            yield return new(memory, null, null);
        }
    }

    /// <summary>Overwrites both regression operands between moves and after the final yielded pair.</summary>
    /// <returns>Paired borrowed buffers.</returns>
    private static async IAsyncEnumerable<(IntegerBatch X, IntegerBatch Y)> Pairs()
    {
        const int width = 2;
        var x = new int[width];
        var y = new int[width];
        yield return (default, default);
        x[0] = 1;
        x[1] = width;
        y[0] = Count;
        const int secondResponse = 5;
        y[1] = secondResponse;
        await Task.Yield();
        yield return (new(x, null, null), new(y, null, null));
        x[0] = Count;
        const int lastResponse = 7;
        y[0] = lastResponse;
        yield return (new(x.AsMemory(0, 1), null, null), new(y.AsMemory(0, 1), null, null));
        Array.Fill(x, int.MinValue);
        Array.Fill(y, int.MaxValue);
    }
}
