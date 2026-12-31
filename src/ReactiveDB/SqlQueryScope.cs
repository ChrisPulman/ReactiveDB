// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Exposes the running query's cancellation and storage to utility functions evaluated inside it.</summary>
/// <param name="Storage">Database file path, or null for an in-memory database.</param>
/// <param name="Token">Query cancellation.</param>
/// <param name="Route">Optional connection-local accessible catalogs.</param>
internal sealed record SqlQueryScope(string? Storage, CancellationToken Token, SqlAttachmentRoute? Route = null)
{
    /// <summary>Case-insensitive substrings identifying queries that need an ambient scope.</summary>
    private static readonly SearchValues<string> Candidates = SearchValues.Create(
        ["sleep_ms", "get_block_size", "app_", "regex", "similar", "format", "printf", "st_contains", "st_intersects", "st_within"],
        StringComparison.OrdinalIgnoreCase);

    /// <summary>Scope of the query whose rows are being produced on this asynchronous flow.</summary>
    private static readonly AsyncLocal<SqlQueryScope?> Ambient = new();

    /// <summary>Gets the scope of the enclosing query, or null outside a scoped query.</summary>
    internal static SqlQueryScope? Active => Ambient.Value;

    /// <summary>Stops long scalar work after the enclosing query is cancelled.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Check() => Active?.Token.ThrowIfCancellationRequested();

    /// <summary>Scopes a query only when it calls a function that reads the scope.</summary>
    /// <param name="sql">Query text.</param>
    /// <param name="rows">Unscoped rows.</param>
    /// <param name="extensions">Database-owned services carrying the storage path.</param>
    /// <param name="token">Query cancellation.</param>
    /// <param name="route">Optional connection-local accessible catalogs.</param>
    /// <returns>Rows produced inside the scope.</returns>
    internal static IAsyncEnumerable<Row> Apply(string sql, IAsyncEnumerable<Row> rows, DatabaseExtensions? extensions, CancellationToken token, SqlAttachmentRoute? route = null) =>
        sql.AsSpan().ContainsAny(Candidates)
            ? new Scoped(rows, new(extensions?.Storage, token, route))
            : rows;

    /// <summary>Rows whose enumeration steps run inside a query scope.</summary>
    /// <param name="rows">Unscoped rows.</param>
    /// <param name="scope">Query scope.</param>
    private sealed class Scoped(IAsyncEnumerable<Row> rows, SqlQueryScope scope) : IAsyncEnumerable<Row>
    {
        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IAsyncEnumerator<Row> GetAsyncEnumerator(CancellationToken cancellationToken = default)
        {
            CancellationTokenSource? linked = null;
            var effective = scope.Token;
            if (cancellationToken.CanBeCanceled && cancellationToken != effective)
            {
                if (effective.CanBeCanceled)
                {
                    linked = CancellationTokenSource.CreateLinkedTokenSource(effective, cancellationToken);
                    effective = linked.Token;
                }
                else
                {
                    effective = cancellationToken;
                }
            }

            var previous = Ambient.Value;
            var active = scope with { Token = effective };
            Ambient.Value = active;
            try
            {
                return new Cursor(rows.GetAsyncEnumerator(effective), active, linked);
            }
            catch
            {
                linked?.Dispose();
                throw;
            }
            finally
            {
                Ambient.Value = previous;
            }
        }
    }

    /// <summary>Starts each inner step with the scope set, so continuations of that step keep it.</summary>
    /// <param name="inner">Unscoped cursor.</param>
    /// <param name="scope">Query scope.</param>
    /// <param name="linked">Owned linked cancellation source.</param>
    private sealed class Cursor(IAsyncEnumerator<Row> inner, SqlQueryScope scope, CancellationTokenSource? linked) : IAsyncEnumerator<Row>
    {
        /// <inheritdoc />
        public Row Current => inner.Current;

        /// <inheritdoc />
        public async ValueTask<bool> MoveNextAsync()
        {
            var previous = Ambient.Value;
            Ambient.Value = scope;
            try
            {
                scope.Token.ThrowIfCancellationRequested();
                return await inner.MoveNextAsync().ConfigureAwait(false);
            }
            finally
            {
                Ambient.Value = previous;
            }
        }

        /// <inheritdoc />
        public async ValueTask DisposeAsync()
        {
            var previous = Ambient.Value;
            Ambient.Value = scope;
            try
            {
                await inner.DisposeAsync().ConfigureAwait(false);
            }
            finally
            {
                Ambient.Value = previous;
                linked?.Dispose();
            }
        }
    }
}
