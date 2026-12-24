// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks source failure propagation and disposal during integer joins.</summary>
public sealed class IntegerJoinFaultTests
{
    /// <summary>Key shared by matching rows.</summary>
    private const int MatchingKey = 7;

    /// <summary>Key reserved for the unmatched build row.</summary>
    private const int UnmatchedKey = 8;

    /// <summary>Build keys containing one match and one unmatched row.</summary>
    private static readonly int[] BuildKeys = [MatchingKey, UnmatchedKey];

    /// <summary>Probe keys containing the matching row.</summary>
    private static readonly int[] ProbeKeys = [MatchingKey];

    /// <summary>A failed build is disposed without starting the probe or emitting a full-join tail.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BuildFailureAfterBatchPropagatesWithoutStartingProbe()
    {
        var expected = new InvalidOperationException("Build failed after its first batch.");
        Exception? actual = null;
        var buildDisposals = 0;
        var probeStarted = false;
        var output = new List<IntegerJoinMatch>();

        try
        {
            await foreach (var batch in Probe().JoinIntegersAsync(Build(), IntegerJoinKind.Full, 1, CancellationToken.None))
            {
                output.AddRange(batch.Span);
            }
        }
        catch (InvalidOperationException exception)
        {
            actual = exception;
        }

        await Assert.That(actual).IsEqualTo(expected);
        await Assert.That(buildDisposals).IsEqualTo(1);
        await Assert.That(probeStarted).IsFalse();
        await Assert.That(output.Count).IsEqualTo(0);

        async IAsyncEnumerable<IntegerBatch> Build()
        {
            await Task.CompletedTask;
            try
            {
                yield return new IntegerBatch(BuildKeys, null, null);
                throw expected;
            }
            finally
            {
                buildDisposals++;
            }
        }

        async IAsyncEnumerable<IntegerBatch> Probe()
        {
            await Task.CompletedTask;
            probeStarted = true;
            yield return new IntegerBatch(ProbeKeys, null, null);
        }
    }

    /// <summary>A failed probe preserves emitted matches and prevents unmatched build rows from being emitted.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProbeFailureAfterBatchPropagatesWithoutUnmatchedRightTail()
    {
        var expected = new InvalidOperationException("Probe failed after its first batch.");
        Exception? actual = null;
        var buildDisposals = 0;
        var probeDisposals = 0;
        var output = new List<IntegerJoinMatch>();

        try
        {
            await foreach (var batch in Probe().JoinIntegersAsync(Build(), IntegerJoinKind.Full, 1, CancellationToken.None))
            {
                output.AddRange(batch.Span);
            }
        }
        catch (InvalidOperationException exception)
        {
            actual = exception;
        }

        await Assert.That(actual).IsEqualTo(expected);
        await Assert.That(buildDisposals).IsEqualTo(1);
        await Assert.That(probeDisposals).IsEqualTo(1);
        await Assert.That(output.Count).IsEqualTo(1);
        await Assert.That(output[0]).IsEqualTo(new(0, 0));

        async IAsyncEnumerable<IntegerBatch> Build()
        {
            await Task.CompletedTask;
            try
            {
                yield return new IntegerBatch(BuildKeys, null, null);
            }
            finally
            {
                buildDisposals++;
            }
        }

        async IAsyncEnumerable<IntegerBatch> Probe()
        {
            await Task.CompletedTask;
            try
            {
                yield return new IntegerBatch(ProbeKeys, null, null);
                throw expected;
            }
            finally
            {
                probeDisposals++;
            }
        }
    }
}
