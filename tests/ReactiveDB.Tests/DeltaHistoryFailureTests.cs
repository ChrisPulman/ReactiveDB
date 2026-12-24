// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks Delta history resolver and asynchronous read failures release owned streams.</summary>
public sealed class DeltaHistoryFailureTests
{
    /// <summary>A read failure propagates unchanged and disposes the resolved stream.</summary>
    /// <param name="actions">Whether to enumerate actions rather than commit summaries.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task AsyncReadFailureDisposesStream(bool actions)
    {
        var failure = new IOException("History read failed.");
        var stream = new TroubleStream(failure, null);
        var error = await Assert.That(async () => await ConsumeAsync(actions, (_, _) => ValueTask.FromResult<Stream>(stream), CancellationToken.None))
            .Throws<IOException>();
        await Assert.That(error).IsSameReferenceAs(failure);
        await Assert.That(stream.ReadStarted).IsTrue();
        await Assert.That(stream.Disposed).IsTrue();
    }

    /// <summary>Resolver exceptions are not replaced by parsing failures.</summary>
    /// <param name="actions">Whether to enumerate action rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ResolverFailurePropagates(bool actions)
    {
        var failure = new IOException("Resolver failed.");
        var error = await Assert.That(async () => await ConsumeAsync(actions, (_, _) => ValueTask.FromException<Stream>(failure), CancellationToken.None))
            .Throws<IOException>();
        await Assert.That(error).IsSameReferenceAs(failure);
    }

    /// <summary>A null resolver stream is rejected explicitly.</summary>
    /// <param name="actions">Whether to enumerate action rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task NullResolvedStreamFails(bool actions) =>
        await Assert.That(async () => await ConsumeAsync(actions, static (_, _) => ValueTask.FromResult<Stream>(null!), CancellationToken.None))
            .Throws<InvalidDataException>();

    /// <summary>A source that ignores cancellation during its read cannot expose success or retain its stream.</summary>
    /// <param name="actions">Whether to enumerate action rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task IgnoredReadCancellationStillDisposes(bool actions)
    {
        using var cancellation = new CancellationTokenSource();
        var stream = new TroubleStream(null, cancellation);
        await Assert.That(async () => await ConsumeAsync(actions, (_, _) => ValueTask.FromResult<Stream>(stream), cancellation.Token))
            .Throws<OperationCanceledException>();
        await Assert.That(stream.ReadStarted).IsTrue();
        await Assert.That(stream.Disposed).IsTrue();
    }

    /// <summary>Consumes one version using either public history API.</summary>
    /// <param name="actions">Selects the action reader.</param>
    /// <param name="resolver">Owned-stream resolver.</param>
    /// <param name="token">Operation cancellation.</param>
    /// <returns>Enumeration completion.</returns>
    private static async Task ConsumeAsync(bool actions, Func<string, CancellationToken, ValueTask<Stream>> resolver, CancellationToken token)
    {
        if (actions)
        {
            _ = await DeltaLakeHistory.ReadActionsAsync(0, 0, resolver, token).ToArrayAsync(CancellationToken.None);
        }
        else
        {
            _ = await DeltaLakeHistory.ReadAsync(0, 0, resolver, token).ToArrayAsync(CancellationToken.None);
        }
    }

    /// <summary>Fails or cancels while asynchronously supplying valid history bytes.</summary>
    /// <param name="failure">Optional read failure.</param>
    /// <param name="cancellation">Optional source canceled during the read.</param>
    private sealed class TroubleStream(Exception? failure, CancellationTokenSource? cancellation) : MemoryStream("{\"commitInfo\":{}}\n"u8.ToArray(), false)
    {
        /// <summary>Gets a value indicating whether an asynchronous source read started.</summary>
        internal bool ReadStarted { get; private set; }

        /// <summary>Gets a value indicating whether the history reader disposed its source.</summary>
        internal bool Disposed { get; private set; }

        /// <inheritdoc/>
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            ReadStarted = true;
            if (failure is not null)
            {
                throw failure;
            }

            if (cancellation is not null)
            {
                await cancellation.CancelAsync();
            }

            return Read(buffer.Span);
        }

        /// <inheritdoc/>
        protected override void Dispose(bool disposing)
        {
            Disposed = true;
            base.Dispose(disposing);
        }
    }
}
