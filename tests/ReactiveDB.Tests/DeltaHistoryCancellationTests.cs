// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks linked cancellation and resolver ownership during history enumeration.</summary>
public sealed class DeltaHistoryCancellationTests
{
    /// <summary>Linked line enumeration strips only the initial BOM and leaves its borrowed stream open.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task BorrowedLinesCompleteWithSeparateConsumerCancellation()
    {
        using var request = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        await using var source = new MemoryStream("\uFEFFfirst\r\n\uFEFFsecond"u8.ToArray());
        var lines = DeltaHistoryLines.ReadAsync(source, source.Capacity, request.Token);
        await using var cursor = lines.GetAsyncEnumerator(consumer.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await Assert.That(cursor.Current.Span.SequenceEqual("first"u8)).IsTrue();
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await Assert.That(cursor.Current.Span.SequenceEqual("\uFEFFsecond"u8)).IsTrue();
        await Assert.That(await cursor.MoveNextAsync()).IsFalse();
        await Assert.That(source.CanRead).IsTrue();
    }

    /// <summary>Completes both streams with independent tokens and releases registrations after success.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task SuccessfulReadReleasesLinkedTokens()
    {
        using var request = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var tokens = new List<CancellationToken>();
        var commits = await DeltaLakeHistory.ReadAsync(0, 0, Open, request.Token).ToArrayAsync(consumer.Token);
        var actions = await DeltaLakeHistory.ReadActionsAsync(0, 0, Open, request.Token).ToArrayAsync(consumer.Token);
        await Assert.That(commits[0].IsBlindAppend is true).IsTrue();
        await Assert.That(actions[0].Name).IsEqualTo("commitInfo");
        await request.CancelAsync();
        await consumer.CancelAsync();
        foreach (var token in tokens)
        {
            await Assert.That(token.IsCancellationRequested).IsFalse();
        }

        ValueTask<Stream> Open(string path, CancellationToken token)
        {
            ArgumentException.ThrowIfNullOrEmpty(path);
            tokens.Add(token);
            return ValueTask.FromResult<Stream>(new MemoryStream("{\"commitInfo\":{\"isBlindAppend\":true}}"u8.ToArray()));
        }
    }

    /// <summary>Cancels commit enumeration after one result without opening another version.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task CommitConsumerCancellationStopsNextVersion()
    {
        using var statement = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var opened = 0;
        var received = CancellationToken.None;
        await using var stream = Log();
        await using var cursor = DeltaLakeHistory.ReadAsync(0, 1, Resolve, statement.Token).GetAsyncEnumerator(consumer.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await Assert.That(stream.CanRead).IsFalse();
        await consumer.CancelAsync();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
        await Assert.That(opened).IsEqualTo(1);
        await Assert.That(received.IsCancellationRequested).IsTrue();

        ValueTask<Stream> Resolve(string path, CancellationToken token)
        {
            ArgumentException.ThrowIfNullOrEmpty(path);
            opened++;
            received = token;
            return ValueTask.FromResult<Stream>(stream);
        }
    }

    /// <summary>Cancels between actions and disposes the active version stream.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ActionCancellationDisposesCurrentStream()
    {
        using var statement = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var opened = 0;
        await using var stream = Log();
        await using (var cursor = DeltaLakeHistory.ReadActionsAsync(0, 1, Resolve, statement.Token).GetAsyncEnumerator(consumer.Token))
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await statement.CancelAsync();
            await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
        }

        await Assert.That(opened).IsEqualTo(1);
        await Assert.That(stream.CanRead).IsFalse();

        ValueTask<Stream> Resolve(string path, CancellationToken token)
        {
            ArgumentException.ThrowIfNullOrEmpty(path);
            token.ThrowIfCancellationRequested();
            opened++;
            return ValueTask.FromResult<Stream>(stream);
        }
    }

    /// <summary>Observes cancellation initiated while the resolver returns its owned stream.</summary>
    /// <param name="actions">Whether to enumerate actions instead of commit summaries.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CancellationDuringResolverDisposesReturnedStream(bool actions)
    {
        using var cancellation = new CancellationTokenSource();
        await using var stream = Log();
        if (actions)
        {
            await Assert.That(async () => await DeltaLakeHistory.ReadActionsAsync(0, 0, Resolve, cancellation.Token).ToArrayAsync()).Throws<OperationCanceledException>();
        }
        else
        {
            await Assert.That(async () => await DeltaLakeHistory.ReadAsync(0, 0, Resolve, cancellation.Token).ToArrayAsync()).Throws<OperationCanceledException>();
        }

        await Assert.That(stream.CanRead).IsFalse();

        async ValueTask<Stream> Resolve(string path, CancellationToken token)
        {
            ArgumentException.ThrowIfNullOrEmpty(path);
            token.ThrowIfCancellationRequested();
            await cancellation.CancelAsync();
            return stream;
        }
    }

    /// <summary>Creates a version with multiple independently valid actions.</summary>
    /// <returns>Readable log bytes.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static MemoryStream Log() => new("{\"commitInfo\":{\"operation\":\"WRITE\"}}\n{\"add\":{\"path\":\"data.parquet\"}}\n"u8.ToArray());
}
