// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Compares selected nullable integer statistics with independent scalar arithmetic.</summary>
public sealed class IntegerStatisticsDifferentialTests
{
    /// <summary>Bits per validity word.</summary>
    private const int Bits = 64;

    /// <summary>Number of dimensions in a pair.</summary>
    private const int Pair = 2;

    /// <summary>Number of validity and selection configurations.</summary>
    private const int Configurations = 16;

    /// <summary>Checks independent X and Y masks and selections around validity-word boundaries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PatternedMasksAndDuplicateSelections()
    {
        const int responseMaskFlag = 4;
        const int responseSelectionFlag = 8;
        int[] lengths = [0, 1, Bits - 1, Bits, Bits + 1, (Pair * Bits) - 1, Pair * Bits, (Pair * Bits) + 1, (Pair * Pair * Bits) + 1];
        foreach (var length in lengths)
        {
            for (var flags = 0; flags < Configurations; flags++)
            {
                var x = Create(length, (flags & 1) != 0, (flags & Pair) != 0, second: false, scenario: flags);
                var y = Create(length, (flags & responseMaskFlag) != 0, (flags & responseSelectionFlag) != 0, second: true, scenario: flags);
                await CheckAsync(x, y);
            }
        }
    }

    /// <summary>Checks synchronous and asynchronous unary and pairwise exact totals.</summary>
    /// <param name="x">Predictor input.</param>
    /// <param name="y">Response input.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(Input x, Input y)
    {
        var predictorBatch = x.Batch();
        var responseBatch = y.Batch();
        var predictorExpected = Measure(x);
        var responseExpected = Measure(y);
        var pairExpected = Regress(x, y);
        await CheckMomentsAsync(predictorBatch.MeasureIntegers(CancellationToken.None), predictorExpected);
        await CheckMomentsAsync(responseBatch.MeasureIntegers(CancellationToken.None), responseExpected);
        await CheckRegressionAsync(predictorBatch.RegressIntegers(responseBatch, CancellationToken.None), pairExpected);
        IntegerBatch[] unary = [default, predictorBatch, default];
        await CheckMomentsAsync(await unary.ToAsyncEnumerable().MeasureIntegersAsync(CancellationToken.None), predictorExpected);
        (IntegerBatch X, IntegerBatch Y)[] pairs = [(default, default), (predictorBatch, responseBatch), (default, default)];
        await CheckRegressionAsync(await pairs.ToAsyncEnumerable().RegressIntegersAsync(CancellationToken.None), pairExpected);
    }

    /// <summary>Builds varied values and independently selected, optionally valid physical lanes.</summary>
    /// <param name="length">Physical and logical lane count.</param>
    /// <param name="masked">Whether validity is present.</param>
    /// <param name="selected">Whether a selection is present.</param>
    /// <param name="second">Whether this is the Y input.</param>
    /// <param name="scenario">Configuration used to vary the pattern.</param>
    /// <returns>Borrowed batch fixture.</returns>
    private static Input Create(int length, bool masked, bool selected, bool second, int scenario) =>
        new(
            CreateValues(length, second, scenario),
            masked ? CreateMask(length, second, scenario) : null,
            selected ? CreateSelection(length, second, scenario) : null);

    /// <summary>Creates patterned physical values including integer extrema.</summary>
    /// <param name="length">Physical value count.</param>
    /// <param name="second">Whether this is the Y input.</param>
    /// <param name="scenario">Configuration used to vary the pattern.</param>
    /// <returns>Physical values.</returns>
    private static int[] CreateValues(int length, bool second, int scenario)
    {
        const int valueStride = 1_000_003;
        const int valueScenarioStride = 7_919;
        var values = new int[length];
        for (var index = 0; index < length; index++)
        {
            var magnitude = (index * valueStride) + (scenario * valueScenarioStride) + 1;
            values[index] = ((index + (second ? 1 : 0)) & 1) == 0 ? magnitude : -magnitude;
        }

        if (length > 0)
        {
            values[0] = second ? int.MaxValue : int.MinValue;
        }

        if (length > 1)
        {
            values[1] = second ? int.MinValue : int.MaxValue;
        }

        return values;
    }

    /// <summary>Creates patterned validity words with boundary overrides.</summary>
    /// <param name="length">Physical value count.</param>
    /// <param name="second">Whether this is the Y input.</param>
    /// <param name="scenario">Configuration used to vary the pattern.</param>
    /// <returns>Physical validity words.</returns>
    private static ulong[] CreateMask(int length, bool second, int scenario)
    {
        const int maskStride = 3;
        const int maskScenarioStride = 5;
        const int maskPeriod = 7;
        const int maskPresent = 4;
        var mask = new ulong[(length + Bits - 1) / Bits];
        for (var index = 0; index < length; index++)
        {
            if (((index * maskStride) + (scenario * maskScenarioStride) + (second ? 1 : 0)) % maskPeriod < maskPresent)
            {
                mask[index / Bits] |= 1UL << (index % Bits);
            }
        }

        SetBoundaryMask(mask, length, second);
        return mask;
    }

    /// <summary>Creates patterned selection indices with duplicate and boundary overrides.</summary>
    /// <param name="length">Logical and physical value count.</param>
    /// <param name="second">Whether this is the Y input.</param>
    /// <param name="scenario">Configuration used to vary the pattern.</param>
    /// <returns>Logical-to-physical indices.</returns>
    private static int[] CreateSelection(int length, bool second, int scenario)
    {
        const int selectionStride = 37;
        const int selectionScenarioStride = 11;
        const int selectionOffset = 5;
        var selection = new int[length];
        for (var lane = 0; lane < length; lane++)
        {
            selection[lane] = ((lane * selectionStride) + (scenario * selectionScenarioStride) + (second ? selectionOffset : 0)) % length;
        }

        SetBoundarySelection(selection, second);
        return selection;
    }

    /// <summary>Forces independently valid and null values on either side of a mask-word boundary.</summary>
    /// <param name="mask">Physical validity words.</param>
    /// <param name="length">Physical value count.</param>
    /// <param name="second">Whether this is the Y input.</param>
    private static void SetBoundaryMask(ulong[] mask, int length, bool second)
    {
        if (length == 0)
        {
            return;
        }

        mask[0] |= 1UL;
        if (length > 1)
        {
            mask[0] |= 1UL << 1;
        }

        if (length <= Bits)
        {
            return;
        }

        if (second)
        {
            mask[0] &= ~(1UL << (Bits - 1));
            mask[1] |= 1UL;
        }
        else
        {
            mask[0] |= 1UL << (Bits - 1);
            mask[1] &= ~1UL;
        }

        if (length <= Pair * Bits)
        {
            return;
        }

        if (second)
        {
            mask[1] &= ~(1UL << (Bits - 1));
            mask[Pair] |= 1UL;
        }
        else
        {
            mask[1] |= 1UL << (Bits - 1);
            mask[Pair] &= ~1UL;
        }
    }

    /// <summary>Forces repeated indices and crossed positions at the first 64-bit boundary.</summary>
    /// <param name="selection">Logical-to-physical indices.</param>
    /// <param name="second">Whether this is the Y input.</param>
    private static void SetBoundarySelection(int[] selection, bool second)
    {
        if (selection.Length > 1)
        {
            selection[0] = second ? 1 : 0;
            selection[1] = selection[0];
        }

        if (selection.Length > Bits)
        {
            selection[Pair] = second ? Bits : Bits - 1;
            selection[Pair + 1] = second ? Bits - 1 : Bits;
        }

        if (selection.Length <= Pair * Bits)
        {
            return;
        }

        selection[Pair * Pair] = second ? Pair * Bits : (Pair * Bits) - 1;
        selection[(Pair * Pair) + 1] = second ? (Pair * Bits) - 1 : Pair * Bits;
    }

    /// <summary>Calculates unary moments by reading each valid logical lane.</summary>
    /// <param name="input">Source fixture.</param>
    /// <returns>Exact scalar moments.</returns>
    private static Exact Measure(Input input)
    {
        var result = default(Exact);
        for (var lane = 0; lane < input.Count; lane++)
        {
            var index = input.Index(lane);
            if (input.Valid(index))
            {
                result = result.Add(input.Values[index]);
            }
        }

        return result;
    }

    /// <summary>Calculates exact pairwise moments by independently mapping each side's logical lane.</summary>
    /// <param name="x">Predictor fixture.</param>
    /// <param name="y">Response fixture.</param>
    /// <returns>Pairwise moments and sum of products.</returns>
    private static (Exact X, Exact Y, Int128 Products) Regress(Input x, Input y)
    {
        var first = default(Exact);
        var second = default(Exact);
        Int128 products = 0;
        for (var lane = 0; lane < x.Count; lane++)
        {
            var xi = x.Index(lane);
            var yi = y.Index(lane);
            if (!x.Valid(xi) || !y.Valid(yi))
            {
                continue;
            }

            var xv = x.Values[xi];
            var yv = y.Values[yi];
            first = first.Add(xv);
            second = second.Add(yv);
            products += (Int128)xv * yv;
        }

        return (first, second, products);
    }

    /// <summary>Checks all exact unary accumulators.</summary>
    /// <param name="actual">Computed result.</param>
    /// <param name="expected">Scalar reference.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckMomentsAsync(IntegerMoments actual, Exact expected)
    {
        await Assert.That(actual.Count).IsEqualTo(expected.Count);
        await Assert.That(actual.Sum).IsEqualTo(expected.Sum);
        await Assert.That(actual.SumSquares).IsEqualTo(expected.Squares);
    }

    /// <summary>Checks pair count, both sides' moments and products.</summary>
    /// <param name="actual">Computed result.</param>
    /// <param name="expected">Scalar reference.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckRegressionAsync(IntegerRegression actual, (Exact X, Exact Y, Int128 Products) expected)
    {
        await Assert.That(actual.Count).IsEqualTo(expected.X.Count);
        await CheckMomentsAsync(actual.X, expected.X);
        await CheckMomentsAsync(actual.Y, expected.Y);
        await Assert.That(actual.SumProducts).IsEqualTo(expected.Products);
    }

    /// <summary>One independently selected physical input.</summary>
    /// <param name="Values">Physical values.</param>
    /// <param name="Mask">Optional validity words.</param>
    /// <param name="Selection">Optional logical-to-physical selection.</param>
    private readonly record struct Input(int[] Values, ulong[]? Mask, int[]? Selection)
    {
        /// <summary>Gets logical lane count.</summary>
        internal int Count => Selection?.Length ?? Values.Length;

        /// <summary>Builds the public borrowed batch.</summary>
        /// <returns>Batch over fixture buffers.</returns>
        internal IntegerBatch Batch() => new(
            Values,
            Mask is null ? (ReadOnlyMemory<ulong>?)null : Mask,
            Selection is null ? (ReadOnlyMemory<int>?)null : Selection);

        /// <summary>Maps one logical lane to a physical index.</summary>
        /// <param name="lane">Logical lane.</param>
        /// <returns>Physical index.</returns>
        internal int Index(int lane) => Selection is null ? lane : Selection[lane];

        /// <summary>Tests the physical validity bit.</summary>
        /// <param name="index">Physical index.</param>
        /// <returns>Whether the value is present.</returns>
        internal bool Valid(int index) => Mask is null || (Mask[index / Bits] & (1UL << (index % Bits))) != 0;
    }

    /// <summary>Exact scalar totals for one input.</summary>
    /// <param name="Count">Number of valid values.</param>
    /// <param name="Sum">Sum of values.</param>
    /// <param name="Squares">Sum of squared values.</param>
    private readonly record struct Exact(long Count, Int128 Sum, Int128 Squares)
    {
        /// <summary>Adds one value using widened arithmetic.</summary>
        /// <param name="value">Present integer.</param>
        /// <returns>Updated totals.</returns>
        internal Exact Add(int value) => new(Count + 1, Sum + value, Squares + ((Int128)value * value));
    }
}
