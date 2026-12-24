// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks rolling windows consume selected borrowed lanes before producer buffers change.</summary>
public sealed class IntegerWindowBorrowTests
{
    /// <summary>Rows retained before the current position.</summary>
    private const int Preceding = 1;

    /// <summary>Logical reference sequence including nulls and duplicate selected lanes.</summary>
    private static readonly int?[] Logical = [3, 1, 3, 20, null, 10, null, null, -2];

    /// <summary>Reused values, selection and validity buffers cannot change retained rolling results.</summary>
    /// <param name="following">Required lookahead across asynchronous batch boundaries.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(2)]
    [Arguments(5)]
    public async Task ReusedProducerBuffersDoNotEscape(int following)
    {
        var actual = await Reused().WindowsAsync(Preceding, following, CancellationToken.None).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(Logical.Length);
        for (var index = 0; index < actual.Length; index++)
        {
            var start = Math.Max(0, index - Preceding);
            var end = Math.Min(Logical.Length - 1, index + following);
            var expected = Reference(start, end);
            await Assert.That(actual[index]).IsEqualTo(expected);
            await Assert.That(actual[index].Average).IsEqualTo(expected.Average);
        }
    }

    /// <summary>Computes one window using the independently retained nullable logical sequence.</summary>
    /// <param name="start">First included row.</param>
    /// <param name="end">Last included row.</param>
    /// <returns>Expected scalar window.</returns>
    private static IntegerWindow Reference(int start, int end)
    {
        var count = 0;
        long sum = 0;
        int? minimum = null;
        int? maximum = null;
        for (var position = start; position <= end; position++)
        {
            if (Logical[position] is not { } value)
            {
                continue;
            }

            count++;
            sum += value;
            minimum = minimum.HasValue ? Math.Min(minimum.Value, value) : value;
            maximum = maximum.HasValue ? Math.Max(maximum.Value, value) : value;
        }

        return new(end - start + 1, count, count == 0 ? null : sum, minimum, maximum);
    }

    /// <summary>Overwrites every borrowed buffer after an asynchronous resume and after the final batch.</summary>
    /// <returns>Three batches using exactly the same backing arrays.</returns>
    private static async IAsyncEnumerable<IntegerBatch> Reused()
    {
        int[] values = [1, 2, 3];
        int[] selection = [2, 0, 2];
        ulong[] validity = [0b101];
        yield return new(values, validity, selection);
        await Task.Yield();
        int[] nextValues = [10, 20, 30];
        int[] nextSelection = [1, 2, 0];
        nextValues.CopyTo(values, 0);
        nextSelection.CopyTo(selection, 0);
        validity[0] = 0b011;
        yield return new(values, validity, selection);
        await Task.Yield();
        int[] lastValues = [-1, -2, -3];
        int[] lastSelection = [0, 0, 1];
        lastValues.CopyTo(values, 0);
        lastSelection.CopyTo(selection, 0);
        validity[0] = 0b010;
        yield return new(values, validity, selection);
        await Task.Yield();
        Array.Fill(values, int.MaxValue);
        Array.Clear(selection);
        validity[0] = 0;
    }
}
