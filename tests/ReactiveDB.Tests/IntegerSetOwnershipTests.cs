// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks output ownership and enumeration state for integer set operations.</summary>
public sealed class IntegerSetOwnershipTests
{
    /// <summary>Second non-null value in the left input.</summary>
    private const int SecondValue = 2;

    /// <summary>Distinct value supplied by the right input.</summary>
    private const int RightValue = 3;

    /// <summary>Value stored in null lanes before the producer overwrites its buffers.</summary>
    private const int NullLaneValue = 99;

    /// <summary>First value written after the producer finishes yielding.</summary>
    private const int OverwrittenFirstValue = 98;

    /// <summary>Second value written after the producer finishes yielding.</summary>
    private const int OverwrittenSecondValue = 97;

    /// <summary>Validity mask selecting only the second lane.</summary>
    private const ulong SecondLaneValid = 2;

    /// <summary>Validity mask selecting both lanes.</summary>
    private const ulong BothLanesValid = 3;

    /// <summary>Retained output survives input buffer reuse and a second enumeration.</summary>
    /// <param name="operation">Set operation under test.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(IntegerSetOperation.UnionAll)]
    [Arguments(IntegerSetOperation.Union)]
    public async Task ReusedInputBuffersAndRepeatedEnumeration(IntegerSetOperation operation)
    {
        var right = new[] { IntegerSetData.Batch(RightValue, null, 1) }.ToAsyncEnumerable();
        var query = ReusingBuffers().SetBatchesAsync(right, operation, CancellationToken.None);
        var retained = new List<IntegerBatch>();
        await foreach (var batch in query)
        {
            retained.Add(batch);
        }

        int?[] expected = operation == IntegerSetOperation.UnionAll
            ? [1, null, null, SecondValue, RightValue, null, 1]
            : [1, null, SecondValue, RightValue];
        var second = await IntegerSetData.Read(query);
        var firstAfterSecond = await IntegerSetData.Read(retained.ToAsyncEnumerable());
        await Assert.That(second.AsSpan().SequenceEqual(expected)).IsTrue();
        await Assert.That(firstAfterSecond.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Reuses and overwrites both physical values and their validity mask.</summary>
    /// <returns>Borrowed batches with changing contents.</returns>
    private static async IAsyncEnumerable<IntegerBatch> ReusingBuffers()
    {
        int[] values = [1, NullLaneValue];
        ulong[] validity = [1];
        yield return new IntegerBatch(values, validity, null);
        await Task.Yield();

        values[0] = NullLaneValue;
        values[1] = SecondValue;
        validity[0] = SecondLaneValid;
        yield return new IntegerBatch(values, validity, null);
        await Task.Yield();

        values[0] = OverwrittenFirstValue;
        values[1] = OverwrittenSecondValue;
        validity[0] = BothLanesValid;
    }
}
