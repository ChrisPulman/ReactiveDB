// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Shell;

/// <summary>Writes catalog names for SQL.</summary>
internal static class Names
{
    /// <summary>Writes the name of an entry as an editor needs it.</summary>
    /// <param name="session">Source.</param>
    /// <param name="item">Catalog entry, or null for the source.</param>
    /// <returns>The name in the dialect of the source, or the exact name when the source has no dialect.</returns>
    internal static string Of(IDataSession session, CatalogItem? item)
    {
        if (item is null)
        {
            return session.Name;
        }

        try
        {
            return item switch
            {
                { IsRelation: true } => session.Dialect.Relation(item),
                { Kind: CatalogKind.Column } => session.Dialect.Column(item.Name),
                _ => item.Name,
            };
        }
        catch (NotSupportedException)
        {
            return item.Name;
        }
    }
}
