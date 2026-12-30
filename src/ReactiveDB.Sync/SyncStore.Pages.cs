// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Sync;

/// <summary>Transfers the history in pages with one position for each replica.</summary>
public sealed partial class SyncStore
{
    /// <summary>Creates an endpoint that transfers a history of any length in pages of at most 1,024 changes.</summary>
    /// <param name="operation">Operation name of at most 70 characters. A peer passes the same name to <see cref="PullAsync(ReconnectingDatabaseLink, string, CancellationToken)"/>.</param>
    /// <param name="authorize">Host policy for a certificate identity and this operation name, checked for every request and update.</param>
    /// <returns>A host-served endpoint that does not own this store. It also answers peers that request the complete history.</returns>
    /// <exception cref="ArgumentException">The name is too long or has an invalid character.</exception>
    public SyncLinkServer CreatePagedServer(string operation, Func<string, string, CancellationToken, ValueTask<bool>> authorize)
    {
        // The ordinary endpoint validates the characters of its operation names.
        _ = CreateServer(operation, authorize);
        if (operation.Length > SyncPages.MaximumName)
        {
            throw new ArgumentException("The operation name exceeds 70 characters.", nameof(operation));
        }

        return new(this, operation, authorize, _time);
    }

    /// <summary>Imports all missing changes of a paged endpoint and continues with later ones, also after a reconnection.</summary>
    /// <param name="link">Link to the peer, owned by the host.</param>
    /// <param name="operation">Operation name of the paged endpoint.</param>
    /// <param name="cancellationToken">Stops the import. Complete pages stay imported.</param>
    /// <returns>A task that completes when the link ends.</returns>
    /// <exception cref="ArgumentException">A change is invalid or has an unreasonable clock. The changes of all other replicas were imported before.</exception>
    /// <exception cref="InvalidOperationException">A change identity has different content, or the peer could not answer. The changes of all other replicas were imported before.</exception>
    /// <exception cref="InvalidDataException">The peer sent an unexpected response.</exception>
    /// <exception cref="UnauthorizedAccessException">The peer has no such paged endpoint or refuses this client.</exception>
    public Task PullAsync(ReconnectingDatabaseLink link, string operation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(link);
        return PullAsync(operation, link.WatchQueryAsync, link.ExecuteAsync, cancellationToken);
    }

    /// <summary>Imports all missing changes of a paged endpoint and continues with later ones until the connection ends.</summary>
    /// <param name="link">Reactive link to the peer, owned by the host.</param>
    /// <param name="operation">Operation name of the paged endpoint.</param>
    /// <param name="cancellationToken">Stops the import. Complete pages stay imported.</param>
    /// <returns>A task that completes when the link ends.</returns>
    /// <exception cref="ArgumentException">A change is invalid or has an unreasonable clock. The changes of all other replicas were imported before.</exception>
    /// <exception cref="InvalidOperationException">A change identity has different content, or the peer could not answer. The changes of all other replicas were imported before.</exception>
    /// <exception cref="InvalidDataException">The peer sent an unexpected response.</exception>
    /// <exception cref="UnauthorizedAccessException">The peer has no such paged endpoint or refuses this client.</exception>
    public Task PullAsync(DatabaseLinkClient link, string operation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(link);
        return PullAsync(operation, link.WatchQueryAsync, link.ExecuteAsync, cancellationToken);
    }

    /// <summary>Imports missing pages whenever the peer reports new positions.</summary>
    /// <param name="operation">Base name of the paged endpoint.</param>
    /// <param name="watch">Observes a named query, with a fresh result after each reconnection.</param>
    /// <param name="execute">Executes a named operation once.</param>
    /// <param name="cancellationToken">Stops the import.</param>
    /// <returns>A task that completes when the observation ends.</returns>
    internal Task PullAsync(
        string operation,
        Func<string, CancellationToken, IAsyncEnumerable<QueryObservation>> watch,
        Func<string, CancellationToken, Task<byte[]>> execute,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operation);
        return PumpAsync(
            watch(SyncPages.PositionsName(operation), cancellationToken),
            (observation, token) => PullOriginsAsync(operation, observation, execute, token),
            cancellationToken);
    }

    /// <summary>Reads the next changes of one replica.</summary>
    /// <param name="replica">Origin of the changes.</param>
    /// <param name="position">Exclusive sequence.</param>
    /// <param name="cancellationToken">Request cancellation.</param>
    /// <returns>At most 1,024 changes in ascending sequence.</returns>
    internal async Task<IReadOnlyList<SyncChange>> ReadPageAsync(Guid replica, long position, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var page = new List<SyncChange>();
            if (ReadHistory().Origins.TryGetValue(replica, out var origin))
            {
                var rows = Rows();
                foreach (var sequence in origin.After(position))
                {
                    page.Add(rows[SyncChange.CreateId(replica, sequence)]);
                    if (page.Count == SyncPages.MaximumChanges)
                    {
                        break;
                    }
                }
            }

            return page;
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    /// <summary>Observes the committed history.</summary>
    /// <param name="complete">Whether to deliver all changes instead of the positions.</param>
    /// <param name="cancellationToken">Subscription cancellation.</param>
    /// <param name="captured">Optional signal after a snapshot is captured and before encoding.</param>
    /// <returns>Encoded state of the latest commit.</returns>
    internal async IAsyncEnumerable<DatabaseLinkUpdate> WatchAsync(bool complete, [EnumeratorCancellation] CancellationToken cancellationToken, Func<long, Task>? captured = null)
    {
        await foreach (var snapshot in _file.WatchAsync(cancellationToken).ConfigureAwait(false))
        {
            if (captured is not null)
            {
                await captured(snapshot.Version).ConfigureAwait(false);
            }

            yield return new(snapshot.Version, complete ? EncodeHistory(snapshot) : await ReadPositionsAsync(snapshot, cancellationToken).ConfigureAwait(false));
        }
    }

    /// <summary>Encodes one immutable snapshot without copying the retained history.</summary>
    /// <returns>Complete history rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal byte[] EncodeHistory() => EncodeHistory(_file.Current);

    /// <summary>Checks the captured row count before enumerating the history.</summary>
    /// <param name="snapshot">Observed commit.</param>
    /// <returns>Complete history rows.</returns>
    private static byte[] EncodeHistory(DatabaseSnapshot snapshot)
    {
        var rows = snapshot.Open(Changes).Current.Rows;
        return SyncPages.EncodeHistory(rows.Values, rows.Count);
    }

    /// <summary>Encodes the largest held sequence of each replica.</summary>
    /// <param name="snapshot">Observed commit.</param>
    /// <param name="cancellationToken">Request cancellation.</param>
    /// <returns>Largest sequences at the observed commit.</returns>
    private async Task<byte[]> ReadPositionsAsync(DatabaseSnapshot snapshot, CancellationToken cancellationToken)
    {
        // A commit is visible shortly before the history records it. Both happen inside the gate.
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (snapshot == _file.Current)
            {
                return SyncPages.EncodePositions(ReadHistory().Origins);
            }
        }
        finally
        {
            _ = _gate.Release();
        }

        // A writer overtook this observation. Scan immutable rows outside the writer gate.
        return SyncPages.EncodePositions(snapshot.Open(Changes).Current.Rows.Values, cancellationToken);
    }

    /// <summary>Imports the missing changes of all replicas.</summary>
    /// <param name="operation">Base name of the paged endpoint.</param>
    /// <param name="observation">Positions of the peer.</param>
    /// <param name="execute">Executes a named operation once.</param>
    /// <param name="cancellationToken">Stops the import.</param>
    /// <returns>Import completion.</returns>
    private async Task PullOriginsAsync(string operation, QueryObservation observation, Func<string, CancellationToken, Task<byte[]>> execute, CancellationToken cancellationToken)
    {
        Exception? refused = null;
        foreach (var row in observation.Rows)
        {
            var (replica, last) = SyncPages.DecodePosition(row);
            try
            {
                if (!await PullOriginAsync(operation, replica, last, execute, cancellationToken).ConfigureAwait(false))
                {
                    break;
                }
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException)
            {
                // One bad replica must not keep the changes of the other ones away.
                refused ??= error;
            }
        }

        if (refused is not null)
        {
            await Task.FromException(refused).ConfigureAwait(false);
        }
    }

    /// <summary>Imports the missing changes of one replica page by page.</summary>
    /// <param name="operation">Base name of the paged endpoint.</param>
    /// <param name="replica">Origin of the changes.</param>
    /// <param name="last">Largest sequence that the peer holds.</param>
    /// <param name="execute">Executes a named operation once.</param>
    /// <param name="cancellationToken">Stops the import.</param>
    /// <returns>False when the connection was lost. The observation then delivers fresh positions or fails too.</returns>
    private async Task<bool> PullOriginAsync(string operation, Guid replica, long last, Func<string, CancellationToken, Task<byte[]>> execute, CancellationToken cancellationToken)
    {
        var position = await ReadPositionAsync(replica, cancellationToken).ConfigureAwait(false);
        while (position < last)
        {
            byte[] payload;
            try
            {
                payload = await execute(SyncPages.PageName(operation, replica, position), cancellationToken).ConfigureAwait(false);
            }
            catch (IOException)
            {
                return false;
            }

            var page = SyncPages.Decode(payload, replica, position);
            _ = await ApplyAsync(page, cancellationToken).ConfigureAwait(false);
            position = page[^1].Sequence;
        }

        return true;
    }

    /// <summary>Reads the position of one replica.</summary>
    /// <param name="replica">Origin of the changes.</param>
    /// <param name="cancellationToken">Request cancellation.</param>
    /// <returns>Largest sequence without an earlier gap, or zero.</returns>
    private async Task<long> ReadPositionAsync(Guid replica, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return ReadHistory().Origins.GetValueOrDefault(replica)?.Through ?? 0;
        }
        finally
        {
            _ = _gate.Release();
        }
    }
}
