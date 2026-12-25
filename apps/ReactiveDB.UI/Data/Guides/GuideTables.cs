// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Guides;

/// <summary>Reads the tables and views that questions and tasks can use.</summary>
internal static class GuideTables
{
    /// <summary>Rows of a table above which a query waits until the user starts it.</summary>
    private const long LargeTable = 2_000_000;

    /// <summary>Reports whether tables are small enough to answer every change of the choices.</summary>
    /// <param name="tables">Tables that a query reads completely.</param>
    /// <returns>Whether to run the query at once.</returns>
    internal static bool AreSmall(IEnumerable<TableModel> tables)
    {
        foreach (var table in tables)
        {
            if (table.Rows > LargeTable)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Reports whether two reads found the same tables with the same columns and keys. The number of rows does not count.</summary>
    /// <param name="earlier">Tables of the first read.</param>
    /// <param name="later">Tables of the second read.</param>
    /// <returns>Whether the choices of a page are still valid.</returns>
    internal static bool AreSame(IReadOnlyList<TableModel> earlier, IReadOnlyList<TableModel> later)
    {
        if (earlier.Count != later.Count)
        {
            return false;
        }

        for (var index = 0; index < earlier.Count; index++)
        {
            var (first, second) = (earlier[index], later[index]);
            if (first.Item.Kind != second.Item.Kind || Name(first.Item) != Name(second.Item) || !first.Columns.SequenceEqual(second.Columns) || !first.RowKey.SequenceEqual(second.RowKey))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Names a table with its schema when that is not the usual one, and with the name of an attached database.</summary>
    /// <param name="item">Table or view.</param>
    /// <param name="usual">Schema that needs no mention.</param>
    /// <returns>Display text.</returns>
    internal static string Name(CatalogItem item, string? usual = NativeNames.DefaultSchema)
    {
        var name = item.Schema is null || item.Schema == usual ? item.Name : $"{item.Schema}.{item.Name}";
        return item.Database is null ? name : $"{item.Database}.{name}";
    }

    /// <summary>Reports whether a table belongs to the database and schema that the user opened, and not to another one on the same server.</summary>
    /// <param name="session">Source.</param>
    /// <param name="item">Table or view.</param>
    /// <returns>Whether the table belongs to the opened database.</returns>
    internal static bool IsHome(IDataSession session, CatalogItem item) =>
        item.Database is null && (item.Schema is null or NativeNames.DefaultSchema or "public" or "dbo" || ProviderSession.IsNamedLikeDatabase(session, item.Schema));

    /// <summary>Reads every table and view, including those of attached databases.</summary>
    /// <param name="session">Source.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Definitions, those of the opened database first.</returns>
    internal static async Task<IReadOnlyList<TableModel>> ReadAsync(IDataSession session, CancellationToken cancellationToken)
    {
        if (session.Catalog is not { } catalog)
        {
            return [];
        }

        var tables = new List<TableModel>(await catalog.DatabaseModelAsync(null, null, cancellationToken).ConfigureAwait(false));
        if (session is not NativeSession native)
        {
            var others = tables.FindAll(table => !IsHome(session, table.Item));
            _ = tables.RemoveAll(table => !IsHome(session, table.Item));
            tables.AddRange(others);
            return tables;
        }

        for (var index = 0; index < tables.Count; index++)
        {
            tables[index] = await DescribeAsync(catalog, tables[index], cancellationToken).ConfigureAwait(false);
        }

        await foreach (var item in native.BrowseAsync(null, cancellationToken).ConfigureAwait(false))
        {
            if (item is { Kind: CatalogKind.Database, Database: not null })
            {
                tables.AddRange(await catalog.DatabaseModelAsync(item, null, cancellationToken).ConfigureAwait(false));
            }
        }

        return tables;
    }

    /// <summary>Finds the types of the calculated columns of a view, which the list of all tables leaves out. No row is read.</summary>
    /// <param name="catalog">Catalog of a ReactiveDB database.</param>
    /// <param name="table">Table or view.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The complete definition, or the known one of a view that another connection removes at this moment.</returns>
    private static async ValueTask<TableModel> DescribeAsync(ISchemaCatalog catalog, TableModel table, CancellationToken cancellationToken)
    {
        if (table.Item.Kind is not CatalogKind.View || !HasUnknown(table))
        {
            return table;
        }

        try
        {
            return await catalog.DescribeAsync(table.Item, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException)
        {
            return table;
        }
    }

    /// <summary>Reports whether the source does not tell the type of a column.</summary>
    /// <param name="table">Table or view.</param>
    /// <returns>Whether a type is missing.</returns>
    private static bool HasUnknown(TableModel table)
    {
        foreach (var column in table.Columns)
        {
            if (column.Type.Length == 0)
            {
                return true;
            }
        }

        return false;
    }
}
