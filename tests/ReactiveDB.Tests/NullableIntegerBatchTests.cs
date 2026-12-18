// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Independent scalar equivalence for nullable selected batches.</summary>
public sealed class NullableIntegerBatchTests
{
    /// <summary>Single negative selection.</summary>
    private static readonly int[] Negative = [-1];

    /// <summary>Single out-of-range selection.</summary>
    private static readonly int[] Outside = [1];

    /// <summary>Single valid selection.</summary>
    private static readonly int[] First = [0];

    /// <summary>Extreme test value.</summary>
    private static readonly int[] Extreme = [int.MaxValue];

    /// <summary>Unit test value.</summary>
    private static readonly int[] Unit = [1];

    /// <summary>Checks randomized masks, duplicates, empty selections and vector tails.</summary>
    /// <param name="masked">Whether validity is supplied.</param>
    /// <param name="selected">Whether selection is supplied.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task Differential(bool masked, bool selected)
    {
        const int Cases = 180;
        const int Bits = 64;
        const int Repetitions = 2;
        for (var length = 0; length < Cases; length++)
        {
            var values = new int[length];
            System.Security.Cryptography.RandomNumberGenerator.Fill(System.Runtime.InteropServices.MemoryMarshal.AsBytes(values.AsSpan()));
            var mask = new ulong[(length + Bits - 1) / Bits];
            System.Security.Cryptography.RandomNumberGenerator.Fill(System.Runtime.InteropServices.MemoryMarshal.AsBytes(mask.AsSpan()));
            var selection = new int[length * Repetitions];
            for (var lane = 0; lane < selection.Length; lane++)
            {
                selection[lane] = System.Security.Cryptography.RandomNumberGenerator.GetInt32(length);
            }

            var batch = new IntegerBatch(values, masked ? mask : (ReadOnlyMemory<ulong>?)null, selected ? selection : (ReadOnlyMemory<int>?)null);
            var expected = Scalar(values, masked ? mask : null, selected ? selection : null);
            IntegerBatch[] batches = [default, batch, default];
            var result = await batches.ToAsyncEnumerable().ReduceIntegersAsync(CancellationToken.None);
            await Assert.That(result).IsEqualTo(expected);
            await Assert.That(batch.Count).IsEqualTo(selected ? selection.Length : length);
            await Assert.That(batch.Values.Length).IsEqualTo(length);
        }
    }

    /// <summary>Checks explicit empty selections, null lanes and repeated extremes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EdgeCases()
    {
        const int RepeatCount = 3;
        var values = new[] { int.MaxValue, int.MinValue };
        ulong[] valid = [1];
        ulong[] invalid = [0];
        var empty = new IntegerBatch(values, null, ReadOnlyMemory<int>.Empty);
        var allNull = new IntegerBatch(values, invalid, null);
        var repeated = new IntegerBatch(values, valid, new int[RepeatCount]);
        var result = await new[] { empty, allNull, repeated }.ToAsyncEnumerable().ReduceIntegersAsync(CancellationToken.None);
        await Assert.That(result.Sum).IsEqualTo((Int128)int.MaxValue * RepeatCount);
        await Assert.That(result.Count).IsEqualTo((long)RepeatCount);
        await Assert.That(result.Minimum).IsEqualTo((int?)int.MaxValue);
        await Assert.That(result.Maximum).IsEqualTo((int?)int.MaxValue);
        await Assert.That(empty.Count).IsEqualTo(0);
        var nullResult = await new[] { allNull }.ToAsyncEnumerable().ReduceIntegersAsync(CancellationToken.None);
        await Assert.That(nullResult).IsEqualTo(default(IntegerBatchReduction));
    }

    /// <summary>Checks invalid masks, indices, null streams and cancellation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Validation()
    {
        await Assert.That(static () => new IntegerBatch(new int[1], ReadOnlyMemory<ulong>.Empty, null)).Throws<ArgumentException>();
        await Assert.That(static () => new IntegerBatch(new int[1], null, Negative)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => new IntegerBatch(new int[1], null, Outside)).Throws<ArgumentOutOfRangeException>();
        IAsyncEnumerable<IntegerBatch> missing = null!;
        await Assert.That(async () => await missing.ReduceIntegersAsync(CancellationToken.None)).Throws<ArgumentNullException>();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await AsyncEnumerable.Empty<IntegerBatch>().ReduceIntegersAsync(cancellation.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Checks asynchronous delivery and processor cancellation after delivery.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Delivery()
    {
        var result = await Delayed(null, false).ReduceIntegersAsync(CancellationToken.None);
        await Assert.That(result.Count).IsEqualTo(1L);
        await Assert.That(static async () => await Delayed(null, true).ReduceIntegersAsync(CancellationToken.None)).Throws<InvalidOperationException>();
        using var cancellation = new CancellationTokenSource();
        await Assert.That(async () => await Delayed(cancellation, false).ReduceIntegersAsync(cancellation.Token)).Throws<OperationCanceledException>();
        var indices = new int[1];
        var batch = new IntegerBatch(Unit, null, indices);
        indices[0] = -1;
        await Assert.That(async () => await new[] { batch }.ToAsyncEnumerable().ReduceIntegersAsync(CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        indices[0] = 1;
        await Assert.That(async () => await new[] { batch }.ToAsyncEnumerable().ReduceIntegersAsync(CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Computes independent scalar statistics.</summary>
    /// <param name="values">Physical values.</param>
    /// <param name="mask">Optional physical validity.</param>
    /// <param name="selection">Optional selected indices.</param>
    /// <returns>Expected statistics.</returns>
    private static IntegerBatchReduction Scalar(int[] values, ulong[]? mask, int[]? selection)
    {
        const int Bits = 64;
        Int128 sum = 0;
        long count = 0;
        int? minimum = null;
        int? maximum = null;
        for (var lane = 0; lane < (selection?.Length ?? values.Length); lane++)
        {
            var index = selection is null ? lane : selection[lane];
            if (mask is not null && (mask[index / Bits] & (1UL << (index % Bits))) == 0)
            {
                continue;
            }

            sum += values[index];
            count++;
            minimum = Math.Min(minimum ?? int.MaxValue, values[index]);
            maximum = Math.Max(maximum ?? int.MinValue, values[index]);
        }

        return new(sum, count, minimum, maximum);
    }

    /// <summary>Delivers a selected batch after suspension.</summary>
    /// <param name="cancellation">Optional cancellation source.</param>
    /// <param name="fail">Whether enumeration fails.</param>
    /// <returns>Batches.</returns>
    /// <exception cref="InvalidOperationException">Requested producer failure.</exception>
    private static async IAsyncEnumerable<IntegerBatch> Delayed(CancellationTokenSource? cancellation, bool fail)
    {
        await Task.Yield();
        if (cancellation is not null)
        {
            await cancellation.CancelAsync();
        }

        try
        {
            yield return new IntegerBatch(Extreme, null, First);
            await Task.Yield();
            if (fail)
            {
                throw new InvalidOperationException();
            }
        }
        finally
        {
            await Task.Yield();
        }
    }
}
