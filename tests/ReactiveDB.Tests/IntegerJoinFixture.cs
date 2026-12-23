// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Shared asynchronous join fixtures.</summary>
internal static class IntegerJoinFixture
{
    /// <summary>Yields batches in declaration order.</summary>
    /// <param name="batches">Input key columns.</param>
    /// <returns>A stream of key columns.</returns>
    internal static async IAsyncEnumerable<IntegerBatch> Stream(params IntegerBatch[] batches)
    {
        await Task.CompletedTask;
        foreach (var batch in batches)
        {
            yield return batch;
        }
    }

    /// <summary>Collects a bounded join while checking each emitted batch.</summary>
    /// <param name="kind">Join mode.</param>
    /// <param name="size">Output capacity.</param>
    /// <param name="left">Probe batches.</param>
    /// <param name="right">Build batches.</param>
    /// <returns>All matches in emission order.</returns>
    internal static async Task<IntegerJoinMatch[]> Collect(IntegerJoinKind kind, int size, IntegerBatch[] left, IntegerBatch[] right)
    {
        var result = new List<IntegerJoinMatch>();
        await foreach (var batch in Stream(left).JoinIntegersAsync(Stream(right), kind, size, CancellationToken.None))
        {
            await Assert.That(batch.Length).IsBetween(1, size);
            result.AddRange(batch.Span);
        }

        return [.. result];
    }
}
