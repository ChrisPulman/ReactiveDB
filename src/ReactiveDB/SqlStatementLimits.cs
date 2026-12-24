// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Immutable session limits captured together for binding and streaming.</summary>
internal sealed record SqlStatementLimits
{
    /// <summary>Budget inherited by asynchronous continuations of an evaluation step.</summary>
    private static readonly AsyncLocal<SqlStatementLimits?> Ambient = new();

    /// <summary>Gets the limits for an unconfigured connection.</summary>
    internal static SqlStatementLimits Default { get; } = new();

    /// <summary>Gets the limits of the current statement.</summary>
    internal static SqlStatementLimits Active => Ambient.Value ?? Default;

    /// <summary>Gets the optional precision override.</summary>
    internal SqlBigNumberLimit? BigNumber { get; init; }

    /// <summary>Gets the maximum retained rows per supported buffering operator.</summary>
    internal int BufferRows { get; init; } = int.MaxValue;

    /// <summary>Gets the last permitted recursive generation.</summary>
    internal int Iterations { get; init; } = 1_000_000;

    /// <summary>Gets the maximum number of candidates.</summary>
    internal int Rows { get; init; } = 10_000_000;

    /// <summary>Gets the cumulative logical byte limit.</summary>
    internal int Bytes { get; init; } = 268_435_456;

    /// <summary>Buffers one input, stopping before the first row beyond the configured limit.</summary>
    /// <typeparam name="T">Retained element type.</typeparam>
    /// <param name="source">Input stream.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Completed buffer in encounter order.</returns>
    internal async ValueTask<List<T>> CollectAsync<T>(IAsyncEnumerable<T> source, CancellationToken token)
    {
        var rows = new List<T>();
        await using var cursor = source.GetAsyncEnumerator(token);
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            CheckBuffer(rows.Count + 1L);
            rows.Add(cursor.Current);
        }

        return rows;
    }

    /// <summary>Inserts a distinct key without charging duplicate probes at capacity.</summary>
    /// <typeparam name="T">Physical key type.</typeparam>
    /// <param name="keys">Retained keys.</param>
    /// <param name="key">Candidate key.</param>
    /// <returns>Whether a new key was inserted.</returns>
    internal bool Retain<T>(HashSet<T> keys, T key)
    {
        if (keys.Count < BufferRows)
        {
            return keys.Add(key);
        }

        if (!keys.Contains(key))
        {
            CheckBuffer(keys.Count + 1L);
        }

        return false;
    }

    /// <summary>Checks a dictionary only when a new key would exceed its capacity.</summary>
    /// <typeparam name="TKey">Physical key type.</typeparam>
    /// <typeparam name="TValue">Stored value type.</typeparam>
    /// <param name="entries">Retained keys.</param>
    /// <param name="key">Candidate key.</param>
    internal void CheckKey<TKey, TValue>(Dictionary<TKey, TValue> entries, TKey key)
        where TKey : notnull
    {
        if (entries.Count >= BufferRows && !entries.ContainsKey(key))
        {
            CheckBuffer(entries.Count + 1L);
        }
    }

    /// <summary>Checks capacity before retaining a row or batch.</summary>
    /// <param name="retained">Number of row positions required after retention.</param>
    /// <exception cref="InvalidOperationException">The operator has filled its configured buffer.</exception>
    internal void CheckBuffer(long retained)
    {
        if (retained > BufferRows)
        {
            throw new InvalidOperationException("Query operator exceeded buffer_max_rows.");
        }
    }

    /// <summary>Temporarily installs a captured limit and restores the previous flow on exit.</summary>
    internal readonly record struct Scope : IDisposable
    {
        /// <summary>Previous evaluation context.</summary>
        private readonly SqlStatementLimits? _previous;

        /// <summary>Captured limit for deferred execution.</summary>
        private readonly SqlStatementLimits? _limit;

        /// <summary>Initializes a new instance of the <see cref="Scope"/> struct.</summary>
        /// <param name="limit">Budget for the current operation.</param>
        internal Scope(SqlStatementLimits? limit)
        {
            _previous = Ambient.Value;
            _limit = limit;
            if (!ReferenceEquals(_previous, limit))
            {
                Ambient.Value = limit;
            }
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            if (!ReferenceEquals(_previous, _limit))
            {
                Ambient.Value = _previous;
            }
        }

        /// <summary>Preserves the captured limit through deferred enumeration.</summary>
        /// <param name="rows">Bound query rows.</param>
        /// <returns>Original stream for default connections, otherwise scoped rows.</returns>
        internal IAsyncEnumerable<Row> Capture(IAsyncEnumerable<Row> rows) => _limit is null ? rows : new Stream(rows, _limit);
    }

    /// <summary>Re-enters the statement context for each enumeration operation.</summary>
    /// <param name="rows">Bound rows.</param>
    /// <param name="limit">Captured limits.</param>
    private sealed class Stream(IAsyncEnumerable<Row> rows, SqlStatementLimits limit) : IAsyncEnumerable<Row>
    {
        /// <inheritdoc/>
        public IAsyncEnumerator<Row> GetAsyncEnumerator(CancellationToken cancellationToken = default)
        {
            using var scope = new Scope(limit);
            return new Cursor(rows.GetAsyncEnumerator(cancellationToken), limit);
        }
    }

    /// <summary>Isolates the query budget from the consumer of the rows.</summary>
    /// <param name="inner">Bound enumerator.</param>
    /// <param name="limit">Captured limits.</param>
    private sealed class Cursor(IAsyncEnumerator<Row> inner, SqlStatementLimits limit) : IAsyncEnumerator<Row>
    {
        /// <inheritdoc/>
        public Row Current => inner.Current;

        /// <inheritdoc/>
        public async ValueTask<bool> MoveNextAsync()
        {
            using var scope = new Scope(limit);
            return await inner.MoveNextAsync().ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public async ValueTask DisposeAsync()
        {
            using var scope = new Scope(limit);
            await inner.DisposeAsync().ConfigureAwait(false);
        }
    }
}
