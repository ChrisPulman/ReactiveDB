// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Runs one catalog query of a source and returns named rows, whose names are compared without case for servers.</summary>
/// <param name="sql">Query in the dialect of the source.</param>
/// <param name="parameters">Values by marker, such as <c>@schema</c>, or null.</param>
/// <param name="cancellationToken">Stops the query.</param>
/// <returns>Rows read lazily.</returns>
internal delegate IAsyncEnumerable<IReadOnlyDictionary<string, object?>> CatalogQuery(
    string sql,
    IReadOnlyDictionary<string, object?>? parameters,
    CancellationToken cancellationToken);
