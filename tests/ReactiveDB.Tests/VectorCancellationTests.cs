// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that scalar and vector batch operators observe cancellation at batch and chunk boundaries.</summary>
public sealed class VectorCancellationTests
{
    /// <summary>Batch size used by the cancellation streams.</summary>
    private const int Capacity = 2048;

    /// <summary>Batches offered by an unbounded-looking stream.</summary>
    private const int Offered = 1000;

    /// <summary>Batch whose arrival cancels the statement.</summary>
    private const int CancelAt = 3;

    /// <summary>Every kernel path throws before doing work when the token is already canceled.</summary>
    /// <param name="vector">Whether to use the vector path.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CanceledBeforeWork(bool vector)
    {
        var mode = VectorFixture.Mode(vector);
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        var token = source.Token;
        foreach (var (_, batch) in VectorFixture.Integers(Capacity, VectorFixture.Seed))
        {
            if (batch.Count == 0)
            {
                continue;
            }

            await Assert.That(() => VectorOperators.Filter<long, Int64VectorKernel>(batch, VectorComparison.Less, 0, mode, new int[batch.Count], token))
                .Throws<OperationCanceledException>();
            await Assert.That(() => Reduce(batch, mode, token)).Throws<OperationCanceledException>();
            await Assert.That(() => new Int64GroupedAggregate().Add(batch, batch, mode, token)).Throws<OperationCanceledException>();
        }

        foreach (var (_, batch) in VectorFixture.Doubles(Capacity, VectorFixture.Seed))
        {
            if (batch.Count == 0)
            {
                continue;
            }

            await Assert.That(() => VectorOperators.Filter<double, DoubleVectorKernel>(batch, VectorComparison.Less, 0, mode, new int[batch.Count], token))
                .Throws<OperationCanceledException>();
            await Assert.That(() => Reduce(batch, mode, token)).Throws<OperationCanceledException>();
        }
    }

    /// <summary>Canceling while a stream is processed stops at the next batch boundary without pulling more input.</summary>
    /// <param name="vector">Whether to use the vector path.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CanceledDuringStream(bool vector)
    {
        var mode = VectorFixture.Mode(vector);
        using var integers = new CancelingSource<long>(VectorColumns.Sequence(0, 1, Capacity));
        await Assert.That(async () => await integers.AggregateAsync(mode, integers.Token)).Throws<OperationCanceledException>();
        await Assert.That(integers.Pulled).IsEqualTo(CancelAt);
        using var filtered = new CancelingSource<long>(VectorColumns.Sequence(0, 1, Capacity));
        await Assert.That(async () => await filtered.Where(VectorComparison.Greater, 0, mode, filtered.Token).CountAsync()).Throws<OperationCanceledException>();
        await Assert.That(filtered.Pulled).IsEqualTo(CancelAt);
        using var doubles = new CancelingSource<double>(VectorColumns.Flat<double>(new double[Capacity], null));
        await Assert.That(async () => await doubles.AggregateAsync(mode, doubles.Token)).Throws<OperationCanceledException>();
        await Assert.That(doubles.Pulled).IsEqualTo(CancelAt);
        using var kept = new CancelingSource<double>(VectorColumns.Flat<double>(new double[Capacity], null));
        await Assert.That(async () => await kept.Where(VectorComparison.Equal, 0, mode, kept.Token).CountAsync()).Throws<OperationCanceledException>();
        await Assert.That(kept.Pulled).IsEqualTo(CancelAt);
    }

    /// <summary>Disposing a filtered stream early releases the source without draining it.</summary>
    /// <param name="vector">Whether to use the vector path.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task EarlyDisposalReleasesSource(bool vector)
    {
        var mode = VectorFixture.Mode(vector);
        using var integers = new CancelingSource<long>(VectorColumns.Sequence(0, 1, Capacity));
        var enumerator = integers.Where(VectorComparison.Greater, 0, mode, CancellationToken.None).GetAsyncEnumerator();
        await using (enumerator)
        {
            await Assert.That(await enumerator.MoveNextAsync()).IsTrue();
            await Assert.That(enumerator.Current.Count).IsEqualTo(Capacity - 1);
        }

        await Assert.That(integers.Pulled).IsEqualTo(1);
        await Assert.That(integers.Released).IsTrue();
        await Assert.That(await integers.Where(VectorComparison.Less, 0, mode, CancellationToken.None).CountAsync()).IsEqualTo(Offered);
        await Assert.That(async () => await Failing().Where(VectorComparison.Less, 0, mode, CancellationToken.None).CountAsync()).Throws<InvalidOperationException>();
        using var statement = new CancellationTokenSource();
        using var reader = new CancellationTokenSource();
        var completed = AsyncEnumerable.Empty<VectorBatch<long>>().Where(VectorComparison.Less, 0, mode, statement.Token).GetAsyncEnumerator(reader.Token);
        await using (completed)
        {
            await Assert.That(await completed.MoveNextAsync()).IsFalse();
        }

        using var consumer = new CancellationTokenSource();
        var linked = integers.Where(VectorComparison.Greater, 0, mode, integers.Token).GetAsyncEnumerator(consumer.Token);
        await using (linked)
        {
            await consumer.CancelAsync();
            await Assert.That(async () => await linked.MoveNextAsync()).Throws<OperationCanceledException>();
        }
    }

    /// <summary>Stream operators reject canceled tokens before enumerating and reject missing sources.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CanceledBeforeEnumeration()
    {
        using var integers = new CancelingSource<long>(VectorColumns.Sequence(0, 1, 1));
        using var doubles = new CancelingSource<double>(VectorColumns.Constant(1.0, false, 1));
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        await Assert.That(async () => await integers.AggregateAsync(VectorExecution.Vector, canceled.Token)).Throws<OperationCanceledException>();
        await Assert.That(async () => await integers.Where(VectorComparison.Equal, 0, VectorExecution.Vector, canceled.Token).CountAsync()).Throws<OperationCanceledException>();
        await Assert.That(async () => await doubles.AggregateAsync(VectorExecution.Vector, canceled.Token)).Throws<OperationCanceledException>();
        await Assert.That(async () => await doubles.Where(VectorComparison.Equal, 0, VectorExecution.Vector, canceled.Token).CountAsync()).Throws<OperationCanceledException>();
        await Assert.That(integers.Pulled + doubles.Pulled).IsEqualTo(0);
        IAsyncEnumerable<VectorBatch<long>>? missing = null;
        IAsyncEnumerable<VectorBatch<double>>? absent = null;
        await Assert.That(async () => await missing!.AggregateAsync(VectorExecution.Vector, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => missing!.Where(VectorComparison.Equal, 0, VectorExecution.Vector, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await absent!.AggregateAsync(VectorExecution.Vector, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => absent!.Where(VectorComparison.Equal, 0, VectorExecution.Vector, CancellationToken.None)).Throws<ArgumentNullException>();
    }

    /// <summary>Yields one batch, then fails.</summary>
    /// <returns>A failing source.</returns>
    /// <exception cref="InvalidOperationException">The source fails.</exception>
    private static async IAsyncEnumerable<VectorBatch<long>> Failing()
    {
        await Task.Yield();
        yield return default;
        throw new InvalidOperationException();
    }

    /// <summary>Reduces an integer batch.</summary>
    /// <param name="batch">Input batch.</param>
    /// <param name="mode">Implementation.</param>
    /// <param name="token">Cancellation.</param>
    private static void Reduce(in VectorBatch<long> batch, VectorExecution mode, CancellationToken token)
    {
        var state = default(Int64Aggregate);
        VectorOperators.Reduce(batch, mode, ref state, token);
    }

    /// <summary>Reduces a double batch.</summary>
    /// <param name="batch">Input batch.</param>
    /// <param name="mode">Implementation.</param>
    /// <param name="token">Cancellation.</param>
    private static void Reduce(in VectorBatch<double> batch, VectorExecution mode, CancellationToken token)
    {
        var state = default(DoubleAggregate);
        VectorOperators.Reduce(batch, mode, ref state, token);
    }

    /// <summary>A long stream that cancels its own statement token when a given batch arrives and ignores cancellation itself.</summary>
    /// <typeparam name="T">Element type.</typeparam>
    /// <param name="column">Column repeated in every batch.</param>
    private sealed class CancelingSource<T>(VectorColumn<T> column) : IAsyncEnumerable<VectorBatch<T>>, IDisposable
        where T : unmanaged, System.Numerics.INumber<T>
    {
        /// <summary>Statement cancellation.</summary>
        private readonly CancellationTokenSource _source = new();

        /// <summary>Gets the statement token.</summary>
        internal CancellationToken Token => _source.Token;

        /// <summary>Gets the number of batches handed to the operator.</summary>
        internal int Pulled { get; private set; }

        /// <summary>Gets a value indicating whether the source enumerator was disposed.</summary>
        internal bool Released { get; private set; }

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public void Dispose() => _source.Dispose();

        /// <inheritdoc/>
        public async IAsyncEnumerator<VectorBatch<T>> GetAsyncEnumerator(CancellationToken cancellationToken = default)
        {
            await Task.CompletedTask;
            try
            {
                for (var batch = 0; batch < Offered; batch++)
                {
                    Pulled++;
                    if (Pulled == CancelAt)
                    {
                        await _source.CancelAsync();
                    }

                    yield return new(column, null);
                }
            }
            finally
            {
                await Task.Yield();
                Released = true;
            }
        }
    }
}
