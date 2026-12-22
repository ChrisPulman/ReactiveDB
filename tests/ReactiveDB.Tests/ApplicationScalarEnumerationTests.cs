// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks independent consumer cancellation and ambient scope restoration.</summary>
public sealed class ApplicationScalarEnumerationTests
{
    /// <summary>Checks that either independently supplied token cancels an active callback scope.</summary>
    /// <param name="cancelConsumer">Whether cancellation originates from enumeration.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task IndependentTokensAreLinked(bool cancelConsumer)
    {
        using var query = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var observed = CancellationToken.None;
        var source = new Probe(async () =>
        {
            observed = SqlQueryScope.Active!.Token;
            await (cancelConsumer ? consumer : query).CancelAsync();
            observed.ThrowIfCancellationRequested();
        });
        var rows = SqlQueryScope.Apply("SELECT app_probe(1)", source, null, query.Token);
        await using var cursor = rows.GetAsyncEnumerator(consumer.Token);
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
        await Assert.That(observed.IsCancellationRequested).IsTrue();
        await Assert.That(SqlQueryScope.Active).IsNull();
    }

    /// <summary>Checks nested synchronous failures restore the outer scope and then clear it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NestedSynchronousFaultRestoresScopes()
    {
        using var outerToken = new CancellationTokenSource();
        using var innerToken = new CancellationTokenSource();
        SqlQueryScope? restored = null;
        SqlQueryScope? nested = null;
        var failing = new Probe(() =>
        {
            nested = SqlQueryScope.Active;
            throw new InvalidOperationException("probe failure");
        });
        await using var inner = SqlQueryScope.Apply("SELECT app_inner(1)", failing, null, innerToken.Token).GetAsyncEnumerator();
        var source = new Probe(async () =>
        {
            try
            {
                _ = await inner.MoveNextAsync();
            }
            finally
            {
                restored = SqlQueryScope.Active;
            }
        });
        var outer = SqlQueryScope.Apply("SELECT app_outer(1)", source, null, outerToken.Token);
        await using var cursor = outer.GetAsyncEnumerator();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<InvalidOperationException>();
        await Assert.That(nested!.Token).IsEqualTo(innerToken.Token);
        await Assert.That(restored!.Token).IsEqualTo(outerToken.Token);
        await Assert.That(SqlQueryScope.Active).IsNull();
    }

    /// <summary>Restores the parent when acquiring an inner enumerator fails.</summary>
    /// <param name="linked">Whether the query also supplies cancellation.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task AcquisitionFailure(bool linked)
    {
        using var query = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var source = new Probe(static () => ValueTask.CompletedTask) { Reject = true };
        var rows = SqlQueryScope.Apply("SELECT app_probe()", source, null, linked ? query.Token : CancellationToken.None);
        await Assert.That(async () =>
        {
            await using var cursor = rows.GetAsyncEnumerator(consumer.Token);
            _ = await cursor.MoveNextAsync();
        }).Throws<InvalidOperationException>();
        await Assert.That(SqlQueryScope.Active).IsNull();
    }

    /// <summary>Provides a cursor whose move throws synchronously when requested.</summary>
    /// <param name="move">Action executed during a move.</param>
    private sealed class Probe(Func<ValueTask> move) : IAsyncEnumerable<IReadOnlyDictionary<string, object?>>, IAsyncEnumerator<IReadOnlyDictionary<string, object?>>
    {
        /// <inheritdoc />
        public IReadOnlyDictionary<string, object?> Current => new Dictionary<string, object?>();

        /// <summary>Gets a value indicating whether acquisition fails.</summary>
        internal bool Reject { get; init; }

        /// <inheritdoc />
        /// <exception cref="InvalidOperationException">Acquisition failed.</exception>
        public IAsyncEnumerator<IReadOnlyDictionary<string, object?>> GetAsyncEnumerator(CancellationToken cancellationToken = default) =>
            Reject ? throw new InvalidOperationException("Rejected") : this;

        /// <inheritdoc />
        public async ValueTask<bool> MoveNextAsync()
        {
            await move();
            return false;
        }

        /// <inheritdoc />
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
