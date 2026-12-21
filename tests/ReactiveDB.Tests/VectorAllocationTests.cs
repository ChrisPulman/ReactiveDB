// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks allocation behavior of the batch kernels and stream operators.</summary>
public sealed class VectorAllocationTests
{
    /// <summary>Rows per prepared batch.</summary>
    private const int Capacity = 2048;

    /// <summary>Batches per stream.</summary>
    private const int Batches = 100;

    /// <summary>Upper bound for per-statement bookkeeping that does not depend on row count.</summary>
    private const long StatementBudget = 4096;

    /// <summary>Selection repeats in generated inputs and slack factor for owned selections.</summary>
    private const int Repeats = 2;

    /// <summary>Filter and reduction kernels allocate nothing on prepared inputs for every encoding and path.</summary>
    /// <param name="vector">Whether to use the vector path.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task KernelsDoNotAllocate(bool vector)
    {
        var mode = VectorFixture.Mode(vector);
        var integers = VectorFixture.Integers(Capacity, VectorFixture.Seed);
        var doubles = VectorFixture.Doubles(Capacity, VectorFixture.Seed);
        var destination = new int[Capacity * Repeats];
        var groups = new Int64GroupedAggregate();
        _ = Run(integers, doubles, destination, groups, mode);
        var before = GC.GetAllocatedBytesForCurrentThread();
        var selected = Run(integers, doubles, destination, groups, mode);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(allocated).IsEqualTo(0L);
        await Assert.That(selected).IsGreaterThan(0);
    }

    /// <summary>Stream aggregation allocates a bounded amount independent of the number of rows.</summary>
    /// <param name="vector">Whether to use the vector path.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [NotInParallel]
    [Arguments(false)]
    [Arguments(true)]
    public async Task StreamAggregationIsBounded(bool vector)
    {
        var mode = VectorFixture.Mode(vector);
        var values = new long[Capacity];
        var batch = new VectorBatch<long>(VectorColumns.Flat<long>(values, null), null);
        var batches = Repeat(batch);
        const int warmups = 3;
        const int measurements = 3;
        for (var iteration = 0; iteration < warmups + measurements; iteration++)
        {
            // Warm the same call site and measure only a synchronously consumed in-memory stream.
            var before = GC.GetAllocatedBytesForCurrentThread();
            var pending = batches.ToAsyncEnumerable().AggregateAsync(mode, CancellationToken.None);
            var completed = pending.IsCompletedSuccessfully;
            var result = await pending;
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            await Assert.That(completed).IsTrue();
            await Assert.That(result.Count).IsEqualTo((long)Capacity * Batches);
            if (iteration >= warmups)
            {
                await Assert.That(allocated).IsLessThan(StatementBudget);
            }
        }
    }

    /// <summary>Stream filtering allocates one owned selection per batch, proportional to its logical rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StreamFilterOwnsOneSelectionPerBatch()
    {
        const int IndexBytes = sizeof(int);
        var values = new long[Capacity];
        var batch = new VectorBatch<long>(VectorColumns.Flat<long>(values, null), null);
        var batches = Repeat(batch);
        var before = GC.GetAllocatedBytesForCurrentThread();
        var selections = 0;
        await foreach (var filtered in batches.ToAsyncEnumerable().Where(VectorComparison.Equal, 0, VectorExecution.Vector, CancellationToken.None))
        {
            selections += filtered.Count;
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(selections).IsEqualTo(Capacity * Batches);
        await Assert.That(allocated).IsLessThan(((long)Capacity * IndexBytes * Batches * Repeats) + StatementBudget);
    }

    /// <summary>Creates a stream of identical batches.</summary>
    /// <param name="batch">Batch to repeat.</param>
    /// <returns>Batches.</returns>
    private static VectorBatch<long>[] Repeat(in VectorBatch<long> batch)
    {
        var batches = new VectorBatch<long>[Batches];
        Array.Fill(batches, batch);
        return batches;
    }

    /// <summary>Runs every kernel once over prepared inputs.</summary>
    /// <param name="integers">Integer batches.</param>
    /// <param name="doubles">Double batches.</param>
    /// <param name="destination">Selection destination.</param>
    /// <param name="groups">Grouped aggregate with stable groups.</param>
    /// <param name="mode">Implementation.</param>
    /// <returns>Total selected rows.</returns>
    private static int Run(
        List<(string Name, VectorBatch<long> Batch)> integers,
        List<(string Name, VectorBatch<double> Batch)> doubles,
        int[] destination,
        Int64GroupedAggregate groups,
        VectorExecution mode)
    {
        var selected = 0;
        var whole = default(Int64Aggregate);
        var real = default(DoubleAggregate);
        foreach (var (_, batch) in integers)
        {
            selected += VectorOperators.Filter<long, Int64VectorKernel>(batch, VectorComparison.GreaterOrEqual, 0, mode, destination, CancellationToken.None);
            VectorOperators.Reduce(batch, mode, ref whole, CancellationToken.None);
            groups.Add(batch, batch, mode, CancellationToken.None);
        }

        foreach (var (_, batch) in doubles)
        {
            selected += VectorOperators.Filter<double, DoubleVectorKernel>(batch, VectorComparison.Less, 0, mode, destination, CancellationToken.None);
            VectorOperators.Reduce(batch, mode, ref real, CancellationToken.None);
        }

        return selected;
    }
}
