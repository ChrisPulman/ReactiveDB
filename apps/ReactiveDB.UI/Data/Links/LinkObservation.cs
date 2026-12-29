// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace ReactiveDB.UI.Data.Links;

/// <summary>Turns native memory and database-file commit events into bounded query snapshots.</summary>
internal static class LinkObservation
{
    /// <summary>Evaluations that can be repeated because a commit crossed them.</summary>
    private const int MaximumCrossings = 3;

    /// <summary>Registers before reading to retain commits arriving during the initial evaluation.</summary>
    /// <param name="session">Native memory or database-file session.</param>
    /// <param name="evaluate">Evaluates the bounded named query.</param>
    /// <param name="cancellationToken">Stops evaluations and commit notifications.</param>
    /// <returns>Snapshots tagged with the database's committed version.</returns>
    /// <exception cref="NotSupportedException">The data source does not provide native snapshot versions.</exception>
    internal static async IAsyncEnumerable<DatabaseLinkUpdate> WatchAsync(
        IDataSession session,
        Func<CancellationToken, Task<LinkAnswer>> evaluate,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var changes = Channel.CreateBounded<long>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true, AllowSynchronousContinuations = false });
        var native = session as NativeSession ?? throw new NotSupportedException("Only native databases provide snapshot versions.");
        using var subscription = native.Changes.Subscribe(new ChangeObserver(changes.Writer));
        var previous = await EvaluateAsync(native, evaluate, cancellationToken).ConfigureAwait(false);
        yield return previous;
        await foreach (var _ in changes.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
        {
            var update = await EvaluateAsync(native, evaluate, cancellationToken).ConfigureAwait(false);
            if (update.Version == previous.Version && update.Rows.Span.SequenceEqual(previous.Rows.Span))
            {
                continue;
            }

            previous = update;
            yield return update;
        }
    }

    /// <summary>Retries if a commit crosses execution. A database that changes all the time still publishes rows.</summary>
    /// <param name="session">Database supplying the committed version.</param>
    /// <param name="evaluate">Runs the named query.</param>
    /// <param name="cancellationToken">Stops retries.</param>
    /// <returns>Rows with their version, or after repeated crossings with the version before the evaluation. The crossing commit has queued another evaluation.</returns>
    private static async Task<DatabaseLinkUpdate> EvaluateAsync(NativeSession session, Func<CancellationToken, Task<LinkAnswer>> evaluate, CancellationToken cancellationToken)
    {
        var crossings = 0;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var version = session.Snapshot.Version;
            var answer = await evaluate(cancellationToken).ConfigureAwait(false);
            if (version == session.Snapshot.Version || crossings == MaximumCrossings)
            {
                return new(version, answer.Data.ToArray());
            }

            crossings++;
        }
    }

    /// <summary>Bridges push notifications without blocking the database writer.</summary>
    /// <param name="writer">Receives committed versions.</param>
    internal sealed class ChangeObserver(ChannelWriter<long> writer) : IObserver<long>
    {
        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void OnNext(long value) => writer.TryWrite(value);

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void OnError(Exception error) => writer.TryComplete(error);

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void OnCompleted() => writer.TryComplete();
    }
}
