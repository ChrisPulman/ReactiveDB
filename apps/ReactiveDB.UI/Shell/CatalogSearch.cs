// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Shell;

/// <summary>Searches the names of a whole catalog, including parts that the explorer has not read.</summary>
/// <param name="text">Text that names must contain.</param>
/// <param name="limit">Largest number of results.</param>
/// <param name="cancellationToken">Stops the search.</param>
/// <returns>Matching entries, best first.</returns>
internal delegate IAsyncEnumerable<CatalogItem> CatalogSearch(string text, int limit, CancellationToken cancellationToken);
