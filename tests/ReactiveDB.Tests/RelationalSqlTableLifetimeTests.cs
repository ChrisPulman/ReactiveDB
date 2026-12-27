// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ownership when a relational table consumer stops at a yielded row.</summary>
public sealed class RelationalSqlTableLifetimeTests
{
    /// <summary>Disposing a suspended table reader releases the provider exactly once.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task EarlyDisposalClosesProvider()
    {
        var provider = new OwnedRows(false);
        var function = RelationalSqlTable.Create([new("id", typeof(int))], (_, _) => provider);
        using var statement = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var cursor = function.Reader(new([], [], [], null), statement.Token).GetAsyncEnumerator(consumer.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await Assert.That(cursor.Current[0][0]).IsEqualTo(1);
        await cursor.DisposeAsync();
        await Assert.That(provider.DisposeCount).IsEqualTo(1);
        await Assert.That(provider.ReadCount).IsEqualTo(1);
    }

    /// <summary>A failed release after yielding a row is redacted and attempted once.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task EarlyDisposalRedactsProviderFailure()
    {
        var provider = new OwnedRows(true);
        var function = RelationalSqlTable.Create([new("id", typeof(int))], (_, _) => provider);
        using var statement = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var cursor = function.Reader(new([], [], [], null), statement.Token).GetAsyncEnumerator(consumer.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await Assert.That(cursor.Current[0][0]).IsEqualTo(1);
        var error = await Assert.That(async () => await cursor.DisposeAsync()).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).IsEqualTo("Live database reader failed.");
        await Assert.That(error.InnerException).IsNull();
        await Assert.That(provider.DisposeCount).IsEqualTo(1);
        await Assert.That(provider.ReadCount).IsEqualTo(1);
    }

    /// <summary>A provider cursor recording reads and release attempts.</summary>
    /// <param name="failDispose">Whether release reports a private provider error.</param>
    private sealed class OwnedRows(bool failDispose) : IAsyncEnumerable<IReadOnlyDictionary<string, object?>>, IAsyncEnumerator<IReadOnlyDictionary<string, object?>>
    {
        /// <summary>Gets the number of release attempts.</summary>
        public int DisposeCount { get; private set; }

        /// <summary>Gets the number of row requests.</summary>
        public int ReadCount { get; private set; }

        /// <inheritdoc/>
        public IReadOnlyDictionary<string, object?> Current => new Dictionary<string, object?> { ["id"] = 1 };

        /// <inheritdoc/>
        public IAsyncEnumerator<IReadOnlyDictionary<string, object?>> GetAsyncEnumerator(CancellationToken cancellationToken = default) => this;

        /// <inheritdoc/>
        public ValueTask<bool> MoveNextAsync()
        {
            ReadCount++;
            return ValueTask.FromResult(true);
        }

        /// <inheritdoc/>
        public ValueTask DisposeAsync()
        {
            DisposeCount++;
            return failDispose ? ValueTask.FromException(new InvalidOperationException("Password=private")) : ValueTask.CompletedTask;
        }
    }
}
