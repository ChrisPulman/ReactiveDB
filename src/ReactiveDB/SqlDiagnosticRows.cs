// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Preserves the caller's source for failures during deferred row evaluation.</summary>
/// <param name="sql">Original statement.</param>
/// <param name="rows">Bound rows.</param>
internal sealed class SqlDiagnosticRows(string sql, IAsyncEnumerable<Row> rows) : IAsyncEnumerable<Row>
{
    /// <inheritdoc/>
    public IAsyncEnumerator<Row> GetAsyncEnumerator(CancellationToken cancellationToken = default)
    {
        try
        {
            return new Cursor(sql, rows.GetAsyncEnumerator(cancellationToken));
        }
        catch (Exception error)
        {
            SqlDiagnostic.Attach(error, sql);
            throw;
        }
    }

    /// <summary>Observes asynchronous failures outside the synchronous row path.</summary>
    /// <param name="step">Pending step.</param>
    /// <param name="source">Original caller text.</param>
    /// <returns>Whether a row is available.</returns>
    internal static async ValueTask<bool> CompleteAsync(ValueTask<bool> step, string? source)
    {
        try
        {
            return await step.ConfigureAwait(false);
        }
        catch (Exception error)
        {
            SqlDiagnostic.Attach(error, source);
            throw;
        }
    }

    /// <summary>Attaches diagnostics without changing the error type or moving the bind boundary.</summary>
    /// <param name="source">Caller text.</param>
    /// <param name="inner">Bound enumerator.</param>
    private sealed class Cursor(string source, IAsyncEnumerator<Row> inner) : IAsyncEnumerator<Row>
    {
        /// <summary>The written column names, empty when the rows already carry them.</summary>
        private Dictionary<string, int>? _labels;

        /// <inheritdoc/>
        public Row Current => SqlQuotedNames.Present(inner.Current, ref _labels);

        /// <inheritdoc/>
        public ValueTask<bool> MoveNextAsync()
        {
            try
            {
                var step = inner.MoveNextAsync();
                return step.IsCompletedSuccessfully ? step : CompleteAsync(step, source);
            }
            catch (Exception error)
            {
                SqlDiagnostic.Attach(error, source);
                throw;
            }
        }

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }
}
