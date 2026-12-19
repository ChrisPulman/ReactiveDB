// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Differential checks of vectorized SUM, COUNT, MIN, MAX and AVG against the scalar reference.</summary>
public sealed class VectorAggregateTests
{
    /// <summary>Integer reductions agree with the scalar path and an independent wide reference.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IntegerEquivalence()
    {
        string? failure = null;
        foreach (var size in VectorFixture.Sizes)
        {
            foreach (var (name, batch) in VectorFixture.Integers(size, VectorFixture.Seed))
            {
                var scalar = Reduce(batch, VectorExecution.Scalar);
                var vector = Reduce(batch, VectorExecution.Vector);
                var expected = Reference(batch);
                if (scalar != vector || scalar != expected)
                {
                    failure ??= $"seed {VectorFixture.Seed:X}, {name}, count {batch.Count}: scalar {scalar}, vector {vector}, expected {expected}";
                }
            }
        }

        await Assert.That(failure).IsNull();
    }

    /// <summary>Double reductions agree bit for bit, including summation order, signed zeros and selected NaN payloads.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DoubleEquivalence()
    {
        string? failure = null;
        foreach (var size in VectorFixture.Sizes)
        {
            foreach (var (name, batch) in VectorFixture.Doubles(size, VectorFixture.Seed))
            {
                var scalar = Reduce(batch, VectorExecution.Scalar);
                var vector = Reduce(batch, VectorExecution.Vector);
                if (!Identical(scalar, vector))
                {
                    failure ??= $"seed {VectorFixture.Seed:X}, {name}, count {batch.Count}: scalar {scalar}, vector {vector}";
                }
            }
        }

        await Assert.That(failure).IsNull();
    }

    /// <summary>Finite doubles without nonfinite or signed-zero values also agree with an ordered reference.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FiniteDoubleReference()
    {
        const int Quarters = 64;
        const double Quarter = 4;
        string? failure = null;
        foreach (var size in VectorFixture.Sizes)
        {
            foreach (var (name, batch) in VectorFixture.Doubles(size, VectorFixture.Seed, static (ref state) => (VectorFixture.NextIndex(ref state, Quarters) + 1) / Quarter))
            {
                var vector = Reduce(batch, VectorExecution.Vector);
                var expected = OrderedReference(batch);
                if (!Identical(vector, expected))
                {
                    failure ??= $"seed {VectorFixture.Seed:X}, {name}: vector {vector}, expected {expected}";
                }
            }
        }

        await Assert.That(failure).IsNull();
    }

    /// <summary>Signed zeros and NaN payloads keep the first equal extreme on both paths.</summary>
    /// <param name="vector">Whether to use the vector path.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task FirstEqualExtremes(bool vector)
    {
        var mode = VectorFixture.Mode(vector);
        var payload = BitConverter.Int64BitsToDouble(0x7FF8_0000_0000_0001);
        double[] zeros = [0.0, 0.0, 0.0, 0.0, -0.0, 0.0, 0.0, 0.0, 0.0, -0.0, 1];
        var zero = Reduce(new VectorBatch<double>(VectorColumns.Flat<double>(zeros, null), null), mode);
        await Assert.That(BitConverter.DoubleToInt64Bits(zero.Minimum!.Value)).IsEqualTo(0L);
        double[] negative = [-0.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0, -1];
        var maximum = Reduce(new VectorBatch<double>(VectorColumns.Flat<double>(negative, null), null), mode);
        await Assert.That(BitConverter.DoubleToInt64Bits(maximum.Maximum!.Value)).IsEqualTo(BitConverter.DoubleToInt64Bits(-0.0));
        double[] nans = [1, 2, 3, 4, 5, 6, 7, 8, payload, double.NaN];
        var nan = Reduce(new VectorBatch<double>(VectorColumns.Flat<double>(nans, null), null), mode);
        await Assert.That(BitConverter.DoubleToInt64Bits(nan.Maximum!.Value)).IsEqualTo(BitConverter.DoubleToInt64Bits(payload));
        await Assert.That(nan.Minimum).IsEqualTo(1.0);
        double[] onlyNan = [payload, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN];
        var allNan = Reduce(new VectorBatch<double>(VectorColumns.Flat<double>(onlyNan, null), null), mode);
        await Assert.That(BitConverter.DoubleToInt64Bits(allNan.Minimum!.Value)).IsEqualTo(BitConverter.DoubleToInt64Bits(payload));
    }

    /// <summary>Integer sums stay exact at the extremes and floating sums overflow identically.</summary>
    /// <param name="vector">Whether to use the vector path.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task OverflowBoundaries(bool vector)
    {
        var mode = VectorFixture.Mode(vector);
        const int Length = 1000;
        var maxima = new long[Length];
        Array.Fill(maxima, long.MaxValue);
        var wide = Reduce(new VectorBatch<long>(VectorColumns.Flat<long>(maxima, null), null), mode);
        await Assert.That(wide.Sum).IsEqualTo((Int128)long.MaxValue * Length);
        await Assert.That(wide.Average).IsEqualTo((decimal)long.MaxValue);
        var minima = new long[Length];
        Array.Fill(minima, long.MinValue);
        var low = Reduce(new VectorBatch<long>(VectorColumns.Flat<long>(minima, null), null), mode);
        await Assert.That(low.Sum).IsEqualTo((Int128)long.MinValue * Length);
        var constant = Reduce(new VectorBatch<long>(VectorColumns.Constant(long.MinValue, false, int.MaxValue), null), VectorExecution.Vector);
        await Assert.That(constant.Sum).IsEqualTo((Int128)long.MinValue * int.MaxValue);
        const int Terms = 3;
        var series = Reduce(new VectorBatch<long>(VectorColumns.Sequence(long.MinValue, long.MaxValue, Terms), null), mode);
        Int64Reduction terms = new((Int128)long.MinValue + (long.MinValue + long.MaxValue) + (long.MaxValue - 1), Terms, long.MinValue, long.MaxValue - 1);
        await Assert.That(series).IsEqualTo(terms);
        var large = new double[Length];
        Array.Fill(large, double.MaxValue);
        var infinite = Reduce(new VectorBatch<double>(VectorColumns.Flat<double>(large, null), null), mode);
        await Assert.That(double.IsPositiveInfinity(infinite.Sum)).IsTrue();
        await Assert.That(infinite.Average).IsEqualTo(double.PositiveInfinity);
    }

    /// <summary>Averages and empty results follow SQL identities, and finalization overflow is checked.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AveragesAndEmptyInput()
    {
        const decimal Half = 1.5M;
        const double Average = 1.5;
        const double Sum = 3;
        const long Count = 2;
        const double Maximum = 2;
        long[] values = [1, 2];
        var reduction = Reduce(new VectorBatch<long>(VectorColumns.Flat<long>(values, null), null), VectorExecution.Vector);
        await Assert.That(reduction.Average).IsEqualTo(Half);
        await Assert.That(default(Int64Reduction).Average).IsNull();
        await Assert.That(default(DoubleReduction).Average).IsNull();
        await Assert.That(new DoubleReduction(Sum, Count, 1, Maximum).Average).IsEqualTo(Average);
        await Assert.That(static () => new Int64Reduction(Int128.MaxValue, 1, 0, 0).Average).Throws<OverflowException>();
        var state = default(Int64Aggregate);
        state.Merge(0, long.MaxValue, 0, 0);
        await Assert.That(() => Add(state)).Throws<OverflowException>();
        await Assert.That(Reduce(default(VectorBatch<long>), VectorExecution.Vector)).IsEqualTo(default(Int64Reduction));
        await Assert.That(Reduce(default(VectorBatch<double>), VectorExecution.Vector)).IsEqualTo(default(DoubleReduction));
    }

    /// <summary>Reduces one integer batch.</summary>
    /// <param name="batch">Input batch.</param>
    /// <param name="mode">Implementation.</param>
    /// <returns>Statistics.</returns>
    internal static Int64Reduction Reduce(in VectorBatch<long> batch, VectorExecution mode)
    {
        var state = default(Int64Aggregate);
        VectorOperators.Reduce(batch, mode, ref state, CancellationToken.None);
        return state.Result;
    }

    /// <summary>Reduces one double batch.</summary>
    /// <param name="batch">Input batch.</param>
    /// <param name="mode">Implementation.</param>
    /// <returns>Statistics.</returns>
    internal static DoubleReduction Reduce(in VectorBatch<double> batch, VectorExecution mode)
    {
        var state = default(DoubleAggregate);
        VectorOperators.Reduce(batch, mode, ref state, CancellationToken.None);
        return state.Result;
    }

    /// <summary>Compares double statistics bit for bit, except that the payload of a computed NaN sum is unspecified.</summary>
    /// <param name="left">First statistics.</param>
    /// <param name="right">Second statistics.</param>
    /// <returns>Whether every component has identical bits.</returns>
    internal static bool Identical(in DoubleReduction left, in DoubleReduction right) =>
        left.Count == right.Count
        && (BitConverter.DoubleToInt64Bits(left.Sum) == BitConverter.DoubleToInt64Bits(right.Sum) || (double.IsNaN(left.Sum) && double.IsNaN(right.Sum)))
        && Bits(left.Minimum) == Bits(right.Minimum)
        && Bits(left.Maximum) == Bits(right.Maximum);

    /// <summary>Adds one more input to a copied state.</summary>
    /// <param name="state">State to copy.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static void Add(Int64Aggregate state) => state.Add(1);

    /// <summary>Gets the bits of an optional double.</summary>
    /// <param name="value">Optional value.</param>
    /// <returns>Bits, or null.</returns>
    private static long? Bits(double? value) => value is { } number ? BitConverter.DoubleToInt64Bits(number) : null;

    /// <summary>Independent ordered double reference for finite inputs.</summary>
    /// <param name="batch">Input batch.</param>
    /// <returns>Statistics.</returns>
    private static DoubleReduction OrderedReference(in VectorBatch<double> batch)
    {
        var sum = 0.0;
        long count = 0;
        double? minimum = null;
        double? maximum = null;
        for (var row = 0; row < batch.Count; row++)
        {
            if (!batch.TryRead(row, out var value))
            {
                continue;
            }

            sum += value;
            count++;
            minimum = minimum is { } low && low <= value ? low : value;
            maximum = maximum is { } high && high >= value ? high : value;
        }

        return new(sum, count, minimum, maximum);
    }

    /// <summary>Independent row-by-row integer reference.</summary>
    /// <param name="batch">Input batch.</param>
    /// <returns>Statistics.</returns>
    private static Int64Reduction Reference(in VectorBatch<long> batch)
    {
        Int128 sum = 0;
        long count = 0;
        long? minimum = null;
        long? maximum = null;
        for (var row = 0; row < batch.Count; row++)
        {
            if (!batch.TryRead(row, out var value))
            {
                continue;
            }

            sum += value;
            count++;
            minimum = minimum is { } low && low <= value ? low : value;
            maximum = maximum is { } high && high >= value ? high : value;
        }

        return new(sum, count, minimum, maximum);
    }
}
