// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Differential checks of vectorized comparison filters against the scalar reference and the SQL comparer.</summary>
public sealed class VectorFilterTests
{
    /// <summary>Every comparison operator.</summary>
    private static readonly VectorComparison[] Comparisons =
    [
        VectorComparison.Equal,
        VectorComparison.NotEqual,
        VectorComparison.Less,
        VectorComparison.LessOrEqual,
        VectorComparison.Greater,
        VectorComparison.GreaterOrEqual,
    ];

    /// <summary>Expected physical indices of the repeated selection test.</summary>
    private static readonly int[] Expected = [0, 0, 2, 0];

    /// <summary>Integer filters agree across encodings, selections, validity, sizes and boundary constants.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IntegerEquivalence()
    {
        string? failure = null;
        foreach (var size in VectorFixture.Sizes)
        {
            foreach (var (name, batch) in VectorFixture.Integers(size, VectorFixture.Seed))
            {
                long[] constants = [.. VectorFixture.IntegerConstants, Probe(batch)];
                failure ??= Compare<long, Int64VectorKernel>(name, batch, constants, static (value, constant) => SqlComparison.Compare(value, constant));
            }
        }

        await Assert.That(failure).IsNull();
    }

    /// <summary>Double filters agree across encodings and nonfinite, signed zero and duplicate values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DoubleEquivalence()
    {
        string? failure = null;
        foreach (var size in VectorFixture.Sizes)
        {
            foreach (var (name, batch) in VectorFixture.Doubles(size, VectorFixture.Seed))
            {
                double[] constants = [.. VectorFixture.DoubleConstants, Probe(batch)];
                failure ??= Compare<double, DoubleVectorKernel>(name, batch, constants, Reference);
            }
        }

        await Assert.That(failure).IsNull();
    }

    /// <summary>The double ordering used by the kernels matches the SQL comparer for exactly representable values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DoubleOrderMatchesSql()
    {
        double[] values = [double.NaN, double.PositiveInfinity, double.NegativeInfinity, 0.0, -0.0, 1.5, -2.25, 3, 1e20, -1e20];
        foreach (var left in values)
        {
            foreach (var right in values)
            {
                await Assert.That(Math.Sign(DoubleVectorKernel.Order(left, right))).IsEqualTo(Math.Sign(SqlComparison.Compare(left, right)));
            }
        }
    }

    /// <summary>Repeated selections emit repeated physical indices in logical order on both paths.</summary>
    /// <param name="vector">Whether to use the vector path.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RepeatedSelections(bool vector)
    {
        const long Target = 5;
        var mode = VectorFixture.Mode(vector);
        long[] values = [Target, 1, Target, 9];
        int[] selection = [3, 0, 0, 2, 1, 0];
        var batch = new VectorBatch<long>(VectorColumns.Flat<long>(values, null), selection);
        var destination = new int[batch.Count];
        var count = VectorOperators.Filter<long, Int64VectorKernel>(batch, VectorComparison.Equal, Target, mode, destination, CancellationToken.None);
        await Assert.That(destination.AsSpan(0, count).ToArray()).IsEquivalentTo(Expected);
    }

    /// <summary>Rejects unknown comparisons and short destinations.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsInvalidArguments()
    {
        const int Rows = 3;
        const VectorComparison Unknown = VectorComparison.GreaterOrEqual + 1;
        var batch = new VectorBatch<long>(VectorColumns.Sequence(0, 1, Rows), null);
        await Assert.That(() => VectorOperators.Filter<long, Int64VectorKernel>(batch, (VectorComparison)(-1), 0, VectorExecution.Vector, new int[Rows], CancellationToken.None))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => VectorOperators.Filter<long, Int64VectorKernel>(batch, Unknown, 0, VectorExecution.Vector, new int[Rows], CancellationToken.None))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => VectorOperators.Filter<long, Int64VectorKernel>(batch, VectorComparison.Equal, 0, VectorExecution.Scalar, new int[Rows - 1], CancellationToken.None))
            .Throws<ArgumentException>();
    }

    /// <summary>Picks a value present in the batch so equality filters select rows.</summary>
    /// <typeparam name="T">Element type.</typeparam>
    /// <param name="batch">Input batch.</param>
    /// <returns>A present value, or zero.</returns>
    private static T Probe<T>(VectorBatch<T> batch)
        where T : unmanaged, INumber<T>
    {
        for (var row = 0; row < batch.Count; row++)
        {
            if (batch.TryRead(row, out var value))
            {
                return value;
            }
        }

        return T.Zero;
    }

    /// <summary>Independent double reference: NaN sorts last and equals NaN, signed zeros are equal.</summary>
    /// <param name="value">Left operand.</param>
    /// <param name="constant">Right operand.</param>
    /// <returns>Relative order.</returns>
    private static int Reference(double value, double constant) => (double.IsNaN(value), double.IsNaN(constant)) switch
    {
        (true, true) => 0,
        (true, false) => 1,
        (false, true) => -1,
        _ => value.CompareTo(constant),
    };

    /// <summary>Runs both paths and an independent row-by-row reference for every comparison and constant.</summary>
    /// <typeparam name="T">Element type.</typeparam>
    /// <typeparam name="TKernel">Typed kernels.</typeparam>
    /// <param name="name">Batch description.</param>
    /// <param name="batch">Input batch.</param>
    /// <param name="constants">Right operands.</param>
    /// <param name="order">Independent ordering reference.</param>
    /// <returns>A failure description, or null.</returns>
    private static string? Compare<T, TKernel>(string name, VectorBatch<T> batch, T[] constants, Func<T, T, int> order)
        where T : unmanaged, INumber<T>
        where TKernel : IVectorKernel<T>
    {
        var scalar = new int[batch.Count];
        var vector = new int[batch.Count];
        var expected = new List<int>(batch.Count);
        foreach (var comparison in Comparisons)
        {
            foreach (var constant in constants)
            {
                expected.Clear();
                for (var row = 0; row < batch.Count; row++)
                {
                    if (batch.TryRead(row, out var value) && VectorKernels.Matches(order(value, constant), comparison))
                    {
                        expected.Add(batch.Physical(row));
                    }
                }

                var scalarCount = VectorOperators.Filter<T, TKernel>(batch, comparison, constant, VectorExecution.Scalar, scalar, CancellationToken.None);
                var vectorCount = VectorOperators.Filter<T, TKernel>(batch, comparison, constant, VectorExecution.Vector, vector, CancellationToken.None);
                if (!scalar.AsSpan(0, scalarCount).SequenceEqual(vector.AsSpan(0, vectorCount))
                    || !scalar.AsSpan(0, scalarCount).SequenceEqual(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(expected)))
                {
                    return $"seed {VectorFixture.Seed:X}, {name}, count {batch.Count}, {comparison} {constant}: scalar {scalarCount}, vector {vectorCount}, expected {expected.Count}";
                }
            }
        }

        return null;
    }
}
