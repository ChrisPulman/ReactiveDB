// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>Counts the queries that a catalog runs.</summary>
/// <param name="query">Real query function.</param>
internal sealed class CountingQuery(CatalogQuery query)
{
    /// <summary>Gets the number of queries so far.</summary>
    internal int Count { get; private set; }

    /// <summary>Counts and runs a query.</summary>
    /// <param name="sql">Query.</param>
    /// <param name="parameters">Values by marker, or null.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>Catalog rows.</returns>
    internal IAsyncEnumerable<IReadOnlyDictionary<string, object?>> RunAsync(string sql, IReadOnlyDictionary<string, object?>? parameters, CancellationToken cancellationToken)
    {
        Count++;
        return query(sql, parameters, cancellationToken);
    }
}
