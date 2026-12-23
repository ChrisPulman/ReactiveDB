// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ORC writer cancellation and producer lifetime ownership.</summary>
public sealed class OrcExportCancellationTests
{
    /// <summary>Flushes each accepted row as a separate stripe.</summary>
    private const int StripeRows = 1;

    /// <summary>The physical export schema.</summary>
    private static readonly OrcColumn[] Columns = [new("value", OrcColumnKind.Int)];

    /// <summary>Pre-cancellation writes nothing and never starts the producer.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreCanceledLeavesDestinationUntouched()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var source = new Producer(cancellation, false, false);
        await using var destination = new MemoryStream();
        await Assert.That(async () => await OrcFile.WriteAsync(destination, Columns, source.Rows(), StripeRows, cancellation.Token))
            .Throws<OperationCanceledException>();
        await Assert.That(destination.Length).IsEqualTo(0L);
        await Assert.That(destination.CanWrite).IsTrue();
        await Assert.That(source.Started).IsFalse();
    }

    /// <summary>A producer ignoring cancellation cannot bypass checks after a yielded row or completed enumeration.</summary>
    /// <param name="complete">Whether cancellation occurs on producer completion rather than before another yielded row.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task IgnoredProducerCancellationDisposesSource(bool complete)
    {
        using var cancellation = new CancellationTokenSource();
        var source = new Producer(cancellation, complete, false);
        await using var destination = new MemoryStream();
        await Assert.That(async () => await OrcFile.WriteAsync(destination, Columns, source.Rows(), StripeRows, cancellation.Token))
            .Throws<OperationCanceledException>();
        await Assert.That(source.Started).IsTrue();
        await Assert.That(source.Disposed).IsTrue();
        await Assert.That(destination.CanWrite).IsTrue();
    }

    /// <summary>Producer failures propagate while closing the source enumerator and retaining caller destination ownership.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProducerFailureDisposesSource()
    {
        using var cancellation = new CancellationTokenSource();
        var source = new Producer(cancellation, false, true);
        await using var destination = new MemoryStream();
        await Assert.That(async () => await OrcFile.WriteAsync(destination, Columns, source.Rows(), StripeRows, CancellationToken.None))
            .Throws<InvalidOperationException>().WithMessage("Producer failed.");
        await Assert.That(source.Disposed).IsTrue();
        await Assert.That(destination.CanWrite).IsTrue();
    }

    /// <summary>Tracks iterator cleanup while deliberately ignoring the consumer cancellation token.</summary>
    /// <param name="cancellation">Cancellation source triggered between records.</param>
    /// <param name="complete">Whether to finish after triggering cancellation.</param>
    /// <param name="fail">Whether to throw a producer error instead.</param>
    private sealed class Producer(CancellationTokenSource cancellation, bool complete, bool fail)
    {
        /// <summary>Gets a value indicating whether enumeration started.</summary>
        internal bool Started { get; private set; }

        /// <summary>Gets a value indicating whether iterator cleanup ran.</summary>
        internal bool Disposed { get; private set; }

        /// <summary>Produces one accepted record followed by a deterministic cancellation or failure.</summary>
        /// <returns>The physical row arrays.</returns>
        /// <exception cref="InvalidOperationException">The producer fails after the first row.</exception>
        internal async IAsyncEnumerable<object?[]> Rows()
        {
            await Task.Yield();
            Started = true;
            try
            {
                yield return [1];
                if (fail)
                {
                    throw new InvalidOperationException("Producer failed.");
                }

                await cancellation.CancelAsync();
                if (!complete)
                {
                    const int second = 2;
                    yield return [second];
                }
            }
            finally
            {
                await Task.Yield();
                Disposed = true;
            }
        }
    }
}
