// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Async;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB;

/// <summary>Bridges asynchronous rows to the ReactiveUI.Primitives signal APIs.</summary>
public static class ReactiveStreamsExtensions
{
    /// <summary>Observes materialized SQL results from committed in-memory snapshots.</summary>
    /// <param name="database">Database to observe.</param>
    extension(Database database)
    {
        /// <summary>Observes a query at each committed snapshot.</summary>
        /// <param name="sql">SQL query.</param>
        /// <param name="cancellationToken">Observation cancellation.</param>
        /// <returns>A cold stream of versioned results.</returns>
        public IObservable<QueryObservation> ObserveQuery(string sql, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(database);
            ArgumentException.ThrowIfNullOrWhiteSpace(sql);
            return QueryObservationMaterializer.ObserveSnapshots(database.WatchAsync(cancellationToken), sql, cancellationToken).ToSignal(cancellationToken);
        }
    }

    /// <summary>Observes materialized SQL results from committed file snapshots.</summary>
    /// <param name="database">Database to observe.</param>
    extension(DatabaseFile database)
    {
        /// <summary>Observes a query at each committed snapshot.</summary>
        /// <param name="sql">SQL query.</param>
        /// <param name="cancellationToken">Observation cancellation.</param>
        /// <returns>A cold stream of versioned results.</returns>
        public IObservable<QueryObservation> ObserveQuery(string sql, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(database);
            ArgumentException.ThrowIfNullOrWhiteSpace(sql);
            return QueryObservationMaterializer.ObserveSnapshots(database.WatchAsync(cancellationToken), sql, cancellationToken).ToSignal(cancellationToken);
        }
    }

    /// <summary>Reactive bridges for asynchronous rows.</summary>
    /// <typeparam name="T">The row type.</typeparam>
    /// <param name="source">The rows.</param>
    extension<T>(IAsyncEnumerable<T> source)
    {
        /// <summary>Creates a cold signal without external cancellation.</summary>
        /// <returns>A cold signal.</returns>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public IObservable<T> ToSignal() => source.ToSignal(CancellationToken.None);

        /// <summary>Creates a cold signal; every subscription independently enumerates the rows.</summary>
        /// <param name="cancellationToken">Cancellation for enumeration.</param>
        /// <returns>A cold signal.</returns>
        public IObservable<T> ToSignal(CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(source);
            return Signal.FromAsyncEnumerable(source, cancellationToken);
        }

        /// <summary>Inserts a finite stream as one atomic batch when subscribed.</summary>
        /// <typeparam name="TKey">Destination primary key type.</typeparam>
        /// <param name="destination">Table receiving the batch.</param>
        /// <returns>A cold signal that completes after commit or reports the insertion error.</returns>
        public IObservableAsync<RxVoid> InsertInto<TKey>(Table<TKey, T> destination)
            where TKey : notnull
        {
            ArgumentNullException.ThrowIfNull(source);
            ArgumentNullException.ThrowIfNull(destination);
            return SignalAsyncReactiveExtensions.FromAsync(async cancellationToken =>
            {
                _ = await destination.InsertFromAsync(source, cancellationToken).ConfigureAwait(false);
            });
        }

        /// <summary>Creates a cold asynchronous completion signal that processes rows in order with backpressure.</summary>
        /// <param name="onNext">The asynchronous row callback.</param>
        /// <returns>A cold completion signal.</returns>
        /// <remarks>Subscribe to the returned signal to start enumeration. Callback failures flow to its error channel.</remarks>
        public IObservableAsync<RxVoid> ForEachSignal(Func<T, CancellationToken, ValueTask> onNext)
        {
            ArgumentNullException.ThrowIfNull(source);
            ArgumentNullException.ThrowIfNull(onNext);
            return SignalAsyncReactiveExtensions.FromAsync(async cancellationToken =>
            {
                await using var cursor = source.GetAsyncEnumerator(cancellationToken);
                while (await cursor.MoveNextAsync().ConfigureAwait(false))
                {
                    await onNext(cursor.Current, cancellationToken).ConfigureAwait(false);
                }
            });
        }
    }

    /// <summary>Reactive writes for databases and transactions.</summary>
    /// <param name="executor">Destination for each subscription.</param>
    extension(ISqlExecutor executor)
    {
        /// <summary>Executes the statement once per subscription and emits its affected row count.</summary>
        /// <param name="sql">A single SQL write statement.</param>
        /// <returns>A cold signal that reports errors to the subscriber.</returns>
        public IObservable<long> ExecuteSqlSignal(string sql)
        {
            ArgumentNullException.ThrowIfNull(executor);
            ArgumentNullException.ThrowIfNull(sql);
            return Signal.FromAsync(token => executor.ExecuteSqlAsync(sql, token).AsTask());
        }
    }

    /// <summary>Reactive projections for SQL changes.</summary>
    /// <param name="executor">Destination for each subscription.</param>
    extension(ISqlReturningExecutor executor)
    {
        /// <summary>Executes a RETURNING statement per subscription and emits its projected rows.</summary>
        /// <param name="sql">SQL mutation with a RETURNING clause.</param>
        /// <returns>A cold signal that emits rows after the write succeeds.</returns>
        public IObservable<IReadOnlyDictionary<string, object?>> ExecuteReturningSignal(string sql)
        {
            ArgumentNullException.ThrowIfNull(executor);
            ArgumentNullException.ThrowIfNull(sql);
            return Signal.FromAsync(token => executor.ExecuteReturningAsync(sql, token).AsTask()).SelectMany(static rows => rows);
        }
    }
}
