// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Shell;

/// <summary>Writes page identities.</summary>
internal static class PageKey
{
    /// <summary>Identifies a page about a source or catalog entry.</summary>
    /// <param name="kind">Page kind, such as <c>data</c>.</param>
    /// <param name="session">Source.</param>
    /// <param name="item">Catalog entry, or null for the source.</param>
    /// <returns>The same text for the same content.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Of(string kind, IDataSession session, CatalogItem? item = null) =>
        string.Join('|', kind, session.Name, session.Location, item?.Kind, item?.Database, item?.Schema, item?.Owner, item?.Name);
}
