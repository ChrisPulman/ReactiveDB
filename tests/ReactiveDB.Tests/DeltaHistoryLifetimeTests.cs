// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Checks lazy commit opening and resolver stream ownership across history enumeration.</summary>
public sealed class DeltaHistoryLifetimeTests
{
    /// <summary>Two valid actions in one commit.</summary>
    private const string Commit = "{\"commitInfo\":{\"operation\":\"WRITE\"}}\n{\"add\":{\"path\":\"data\"}}\n";

    /// <summary>Summaries close each commit before delivering it and do not open later versions on early stop.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SummaryDisposesBeforeYieldAndStopsLazily()
    {
        var opens = 0;
        TrackedStream? opened = null;
        ValueTask<Stream> Resolve(string path, CancellationToken token)
        {
            ArgumentException.ThrowIfNullOrEmpty(path);
            token.ThrowIfCancellationRequested();
            opens++;
            opened = new(Commit);
            return ValueTask.FromResult<Stream>(opened);
        }

        await using (var cursor = DeltaLakeHistory.ReadAsync(0, 1, Resolve, CancellationToken.None).GetAsyncEnumerator())
        {
            await Assert.That(opens).IsEqualTo(0);
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(cursor.Current.Version).IsEqualTo(0L);
            await Assert.That(opened!.Disposed).IsTrue();
            await Assert.That(opens).IsEqualTo(1);
        }

        await Assert.That(opens).IsEqualTo(1);
    }

    /// <summary>Stopping action enumeration closes the current commit without opening the next one.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ActionConsumerStopDisposesCurrentStream()
    {
        var opens = 0;
        TrackedStream? opened = null;
        ValueTask<Stream> Resolve(string path, CancellationToken token)
        {
            ArgumentException.ThrowIfNullOrEmpty(path);
            token.ThrowIfCancellationRequested();
            opens++;
            opened = new(Commit);
            return ValueTask.FromResult<Stream>(opened);
        }

        await using (var cursor = DeltaLakeHistory.ReadActionsAsync(0, 1, Resolve, CancellationToken.None).GetAsyncEnumerator())
        {
            await Assert.That(opens).IsEqualTo(0);
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(cursor.Current.Name).IsEqualTo("commitInfo");
            await Assert.That(opens).IsEqualTo(1);
        }

        await Assert.That(opened!.Disposed).IsTrue();
        await Assert.That(opens).IsEqualTo(1);
    }

    /// <summary>Parser faults dispose the active resolver stream in both enumeration modes.</summary>
    /// <param name="actions">Whether to enumerate individual actions.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ParserFailureDisposesResolverStream(bool actions)
    {
        var opened = new TrackedStream("{invalid\n");
        ValueTask<Stream> Resolve(string path, CancellationToken token)
        {
            ArgumentException.ThrowIfNullOrEmpty(path);
            token.ThrowIfCancellationRequested();
            return ValueTask.FromResult<Stream>(opened);
        }
        if (actions)
        {
            await Assert.That(async () => await DeltaLakeHistory.ReadActionsAsync(0, 0, Resolve, CancellationToken.None).ToArrayAsync()).Throws<JsonException>();
        }
        else
        {
            await Assert.That(async () => await DeltaLakeHistory.ReadAsync(0, 0, Resolve, CancellationToken.None).ToArrayAsync()).Throws<JsonException>();
        }

        await Assert.That(opened.Disposed).IsTrue();
    }

    /// <summary>Records disposal of resolver-owned content.</summary>
    /// <param name="text">Commit content.</param>
    private sealed class TrackedStream(string text) : MemoryStream(Encoding.UTF8.GetBytes(text))
    {
        /// <summary>Gets whether the consumer released the stream.</summary>
        internal bool Disposed { get; private set; }

        /// <inheritdoc />
        protected override void Dispose(bool disposing)
        {
            Disposed = true;
            base.Dispose(disposing);
        }
    }
}
