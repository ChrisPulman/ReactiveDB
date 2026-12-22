// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Immutable decimal budget captured by one SQL statement.</summary>
internal sealed class SqlBigNumberLimit
{
    /// <summary>Budget inherited by asynchronous continuations of an evaluation step.</summary>
    private static readonly AsyncLocal<SqlBigNumberLimit?> Ambient = new();

    /// <summary>Exclusive magnitude computed once per setting change.</summary>
    private readonly BigInteger _exclusive;

    /// <summary>Initializes a new instance of the <see cref="SqlBigNumberLimit"/> class.</summary>
    /// <param name="digits">Validated maximum decimal length.</param>
    internal SqlBigNumberLimit(int digits)
    {
        const int radix = 10;
        Digits = digits;
        _exclusive = BigInteger.Pow(radix, digits);
        Bits = _exclusive.GetBitLength();
    }

    /// <summary>Gets the budget in force during binding and evaluation.</summary>
    internal static SqlBigNumberLimit? Active => Ambient.Value;

    /// <summary>Gets the maximum decimal length.</summary>
    internal int Digits { get; }

    /// <summary>Gets the bit length of the first excluded magnitude.</summary>
    internal long Bits { get; }

    /// <summary>Checks the exact magnitude without conversion to text.</summary>
    /// <param name="value">Computed integer.</param>
    /// <returns>Whether the value fits.</returns>
    internal bool Fits(BigInteger value) => BigInteger.Abs(value) < _exclusive;

    /// <summary>Temporarily installs a captured limit and restores the previous flow on exit.</summary>
    internal readonly record struct Scope : IDisposable
    {
        /// <summary>Previous evaluation context.</summary>
        private readonly SqlBigNumberLimit? _previous;

        /// <summary>Captured limit for deferred execution.</summary>
        private readonly SqlBigNumberLimit? _limit;

        /// <summary>Initializes a new instance of the <see cref="Scope"/> struct.</summary>
        /// <param name="limit">Budget for the current operation.</param>
        internal Scope(SqlBigNumberLimit? limit)
        {
            _previous = Ambient.Value;
            _limit = limit;
            if (_previous != limit)
            {
                Ambient.Value = limit;
            }
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            if (_previous != _limit)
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
    /// <param name="limit">Captured precision.</param>
    private sealed class Stream(IAsyncEnumerable<Row> rows, SqlBigNumberLimit limit) : IAsyncEnumerable<Row>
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
    /// <param name="limit">Captured precision.</param>
    private sealed class Cursor(IAsyncEnumerator<Row> inner, SqlBigNumberLimit limit) : IAsyncEnumerator<Row>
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
