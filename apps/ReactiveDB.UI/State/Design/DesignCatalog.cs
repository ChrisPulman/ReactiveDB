// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>Reads names from the catalog of a source.</summary>
internal static class DesignCatalog
{
    /// <summary>Most entries in one list, so that huge databases do not fill the memory.</summary>
    internal const int Limit = 5000;

    /// <summary>Gets the schema or database that contains an entry.</summary>
    /// <param name="item">Entry.</param>
    /// <returns>The scope, or null for the whole source.</returns>
    internal static CatalogItem? Scope(CatalogItem? item) => item switch
    {
        null or { Kind: CatalogKind.Source } => null,
        { Kind: CatalogKind.Database or CatalogKind.Schema } => item,
        { Schema: { } schema } => new(CatalogKind.Schema, schema, schema, null, item.Database),
        { Database: { } database } => new(CatalogKind.Database, database, null, null, database),
        _ => null,
    };

    /// <summary>Lists tables or views. Those next to an entry come first.</summary>
    /// <param name="session">Source.</param>
    /// <param name="near">Entry.</param>
    /// <param name="accepts">Whether an entry is wanted.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The entries, at most <see cref="Limit"/>.</returns>
    internal static async Task<IReadOnlyList<CatalogItem>> RelationsAsync(IDataSession session, CatalogItem near, Func<CatalogItem, bool> accepts, CancellationToken cancellationToken)
    {
        if (session.Catalog is not { } catalog)
        {
            return [];
        }

        var first = new List<CatalogItem>();
        var others = new List<CatalogItem>();
        var root = near.Database is { } database ? new CatalogItem(CatalogKind.Database, database, null, null, database) : null;
        await foreach (var item in WalkAsync(catalog, root, near.Database, cancellationToken).ConfigureAwait(false))
        {
            if (!accepts(item))
            {
                continue;
            }

            (item.Schema == near.Schema ? first : others).Add(item);
            if (first.Count + others.Count == Limit)
            {
                break;
            }
        }

        return [.. first, .. others];
    }

    /// <summary>Lists sequences or functions of one schema.</summary>
    /// <param name="session">Source.</param>
    /// <param name="scope">Entry of the schema.</param>
    /// <param name="kind">Kind of entry.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The entries, at most <see cref="Limit"/>.</returns>
    internal static async Task<IReadOnlyList<CatalogItem>> ProgramsAsync(IDataSession session, CatalogItem? scope, CatalogKind kind, CancellationToken cancellationToken)
    {
        var found = new List<CatalogItem>();
        if (session.Catalog is not { } catalog)
        {
            return found;
        }

        var folder = CatalogEntries.Folder(Scope(scope), string.Empty, kind, 0);
        await foreach (var item in catalog.BrowseAsync(folder, cancellationToken).ConfigureAwait(false))
        {
            found.Add(item);
            if (found.Count == Limit)
            {
                break;
            }
        }

        return found;
    }

    /// <summary>Lists the schemas of a source.</summary>
    /// <param name="session">Source.</param>
    /// <param name="database">Database, or null for the current one.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The schemas, empty when the source has none.</returns>
    internal static async Task<IReadOnlyList<CatalogItem>> SchemasAsync(IDataSession session, string? database, CancellationToken cancellationToken)
    {
        var found = new List<CatalogItem>();
        if (session.Catalog is not { } catalog || (session.Dialect.Features & DialectFeatures.Schemas) == 0)
        {
            return found;
        }

        var parent = database is null ? null : new CatalogItem(CatalogKind.Database, database, null, null, database);
        await foreach (var item in catalog.BrowseAsync(parent, cancellationToken).ConfigureAwait(false))
        {
            if (item.Kind is CatalogKind.Schema && found.Count < Limit)
            {
                found.Add(item);
            }
        }

        return found;
    }

    /// <summary>Reports whether two entries are the same one.</summary>
    /// <param name="left">First entry.</param>
    /// <param name="right">Second entry.</param>
    /// <returns>Whether kind, name, owner, schema and database match.</returns>
    internal static bool IsSame(CatalogItem left, CatalogItem right) =>
        left.Kind == right.Kind
        && left.Name == right.Name
        && left.Owner == right.Owner
        && left.Schema == right.Schema
        && left.Database == right.Database
        && left.Arguments == right.Arguments;

    /// <summary>Finds a sequence or function that was just created, with everything that the source knows about it.</summary>
    /// <param name="session">Source.</param>
    /// <param name="item">Entry with its name and place.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The entry, or null when there is none or several have the same name.</returns>
    internal static async Task<CatalogItem?> ProgramAsync(IDataSession session, CatalogItem item, CancellationToken cancellationToken)
    {
        CatalogItem? found = null;
        foreach (var program in await ProgramsAsync(session, item, item.Kind, cancellationToken).ConfigureAwait(false))
        {
            if (!program.Name.Equals(item.Name, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (found is not null)
            {
                return null;
            }

            found = program;
        }

        return found;
    }

    /// <summary>Gets the names of entries.</summary>
    /// <param name="items">Entries.</param>
    /// <returns>The names.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static IReadOnlyList<string> Names(IReadOnlyList<CatalogItem> items) => SqlList.Map(items, static item => item.Name);

    /// <summary>Reads the tables and views of a database, schema by schema.</summary>
    /// <param name="catalog">Catalog.</param>
    /// <param name="parent">Database or schema, or null for the source.</param>
    /// <param name="database">Name of the wanted database, or null for the current one.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The tables and views.</returns>
    private static async IAsyncEnumerable<CatalogItem> WalkAsync(
        ISchemaCatalog catalog,
        CatalogItem? parent,
        string? database,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var schemas = new List<CatalogItem>();
        await foreach (var item in catalog.BrowseAsync(parent, cancellationToken).ConfigureAwait(false))
        {
            if (item.IsRelation)
            {
                yield return item;
            }
            else if (item.Kind is CatalogKind.Schema && item.Database == database)
            {
                schemas.Add(item);
            }
        }

        foreach (var schema in schemas)
        {
            await foreach (var item in catalog.BrowseAsync(schema, cancellationToken).ConfigureAwait(false))
            {
                if (item.IsRelation)
                {
                    yield return item;
                }
            }
        }
    }
}
