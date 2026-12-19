// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Counts rows delivered by one bound scan during EXPLAIN ANALYZE.</summary>
/// <typeparam name="T">Scan row type.</typeparam>
/// <param name="inner">Measured scan.</param>
/// <param name="counter">Reported row count.</param>
internal sealed class SqlExplainSource<T>(IAsyncEnumerable<T> inner, SqlExplainCounter counter) : IAsyncEnumerable<T>
{
    /// <summary>Gets the measured scan.</summary>
    internal IAsyncEnumerable<T> Inner => inner;

    /// <summary>Gets the reported row count.</summary>
    internal SqlExplainCounter Counter => counter;

    /// <inheritdoc/>
    public async IAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellationToken = default)
    {
        await foreach (var row in inner.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            counter.Add(1);
            yield return row;
        }
    }

    /// <summary>Records rows a closed-form reduction consumed without enumerating them.</summary>
    /// <param name="series">Reduced progression.</param>
    /// <returns>The same progression.</returns>
    internal SqlSeries Reduced(SqlSeries series)
    {
        counter.Add((long)series.Reduce("COUNT", null)!);
        return series;
    }
}
