// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data;

/// <summary>The role of an explorer entry.</summary>
internal enum CatalogKind
{
    /// <summary>An open data source.</summary>
    Source = 0,

    /// <summary>A named schema.</summary>
    Schema = 1,

    /// <summary>A table, worksheet or file.</summary>
    Table = 2,

    /// <summary>A stored query.</summary>
    View = 3,

    /// <summary>A column.</summary>
    Column = 4,
}
