// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Carries the lease of a statement to the reader when asynchronous layers lie between them.</summary>
/// <param name="rows">Rows of one statement.</param>
internal sealed class MemoryFlowRows(IAsyncEnumerable<Row> rows) : IAsyncEnumerable<Row>
{
    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerator<Row> GetAsyncEnumerator(CancellationToken cancellationToken = default) => new Cursor(rows.GetAsyncEnumerator(cancellationToken));

    /// <summary>Wraps rows only when their database shares a budget.</summary>
    /// <param name="rows">Rows of one statement.</param>
    /// <param name="budget">Shared budget, or null.</param>
    /// <returns>The same rows without a budget.</returns>
    internal static IAsyncEnumerable<Row> Wrap(IAsyncEnumerable<Row> rows, MemoryBudget? budget) => budget is null ? rows : new MemoryFlowRows(rows);

    /// <summary>Enters the flow in the context of the reader.</summary>
    /// <param name="inner">Rows of one statement.</param>
    private sealed class Cursor(IAsyncEnumerator<Row> inner) : IAsyncEnumerator<Row>
    {
        /// <summary>Flow of the reader, entered by the first step.</summary>
        private MemoryFlow? _flow;

        /// <inheritdoc/>
        public Row Current => inner.Current;

        /// <inheritdoc/>
        public ValueTask<bool> MoveNextAsync()
        {
            if (_flow is not null)
            {
                return inner.MoveNextAsync();
            }

            _flow = MemoryFlow.Enter();
            return _flow.Relay(inner);
        }

        /// <inheritdoc/>
        public ValueTask DisposeAsync()
        {
            _flow?.Close();
            return inner.DisposeAsync();
        }
    }
}
