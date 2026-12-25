// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Finds every table and view below an explorer entry.</summary>
internal static class RelationList
{
    /// <summary>Schemas that receive tables without a schema.</summary>
    private static readonly string[] DefaultSchemas = ["main", "public", "dbo"];

    /// <summary>Reads the entries.</summary>
    /// <param name="session">Source.</param>
    /// <param name="parent">Database, schema, folder or table, or null for the source.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Tables and views that can be read.</returns>
    internal static async IAsyncEnumerable<CatalogItem> ReadAsync(IDataSession session, CatalogItem? parent, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (parent is { IsRelation: true })
        {
            yield return parent;
            yield break;
        }

        await foreach (var item in session.BrowseAsync(parent, cancellationToken).ConfigureAwait(false))
        {
            if (item.IsRelation)
            {
                yield return item;
                continue;
            }

            if (!Contains(session, item))
            {
                continue;
            }

            await foreach (var relation in ReadAsync(session, item, cancellationToken).ConfigureAwait(false))
            {
                yield return relation;
            }
        }
    }

    /// <summary>Reports whether an entry is in a schema.</summary>
    /// <param name="session">Source of the entry. The database of a MySQL source is its default schema.</param>
    /// <param name="item">Table or view.</param>
    /// <param name="schema">Schema, an attached database that stands for its default schema, or null for the default one.</param>
    /// <returns>Whether the entry is there.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool IsIn(IDataSession session, CatalogItem item, string? schema)
    {
        if (item.Database is { } database)
        {
            return schema == database && (item.Schema is null || Array.IndexOf(DefaultSchemas, item.Schema) >= 0);
        }

        if (schema == item.Schema)
        {
            return true;
        }

        var named = schema ?? item.Schema;
        return (schema is null || item.Schema is null) && (Array.IndexOf(DefaultSchemas, named) >= 0 || (session.Dialect == SqlDialects.MySql && ProviderSession.IsNamedLikeDatabase(session, named)));
    }

    /// <summary>
    /// Reports whether tables can be inside an entry that the user would look into. The other databases of a server are left out. A database that is open for reading only is not.
    /// </summary>
    /// <param name="session">Source.</param>
    /// <param name="item">Entry.</param>
    /// <returns>Whether to look inside.</returns>
    private static bool Contains(IDataSession session, CatalogItem item) => item.Kind switch
    {
        CatalogKind.Folder => item.Contents is CatalogKind.Table or CatalogKind.View,
        CatalogKind.Schema or CatalogKind.Database => !item.IsReadOnly || session is NativeSession,
        _ => false,
    };
}
