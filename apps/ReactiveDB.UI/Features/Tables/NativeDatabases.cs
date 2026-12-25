// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Native;

namespace ReactiveDB.UI.Features.Tables;

/// <summary>Finds the ReactiveDB database that holds a table.</summary>
internal static class NativeDatabases
{
    /// <summary>Gets the database of a table, which can be an attached one.</summary>
    /// <param name="session">Source.</param>
    /// <param name="item">Table, or null for the main database.</param>
    /// <returns>The database, or null when the source is something else or the database is no longer attached.</returns>
    internal static NativeStore? StoreOf(IDataSession? session, CatalogItem? item)
    {
        if (session is not NativeSession native)
        {
            return null;
        }

        var alias = item?.Database;
        return alias is null || native.Attachments.Items.ContainsKey(alias) ? native.Attachments.Store(alias) : null;
    }
}
