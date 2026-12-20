// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Tests catalog keys while binding relation names, without allocating a delegate per statement.</summary>
internal interface ISqlCatalogKeys
{
    /// <summary>Tests whether a catalog key exists.</summary>
    /// <param name="key">Catalog key.</param>
    /// <returns>Whether the relation exists.</returns>
    bool Contains(string key);
}
