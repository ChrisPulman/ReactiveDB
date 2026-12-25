// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>Tells whether the structure of a source can be changed.</summary>
internal static class DesignAccess
{
    /// <summary>Reports whether the structure of a source can be changed.</summary>
    /// <param name="session">Source.</param>
    /// <returns>Whether it can.</returns>
    internal static bool CanChange(IDataSession session) => session.Catalog is not null && Reason(session, null) is null;

    /// <summary>Reports whether a source can be changed and has a feature.</summary>
    /// <param name="session">Source.</param>
    /// <param name="feature">Feature.</param>
    /// <returns>Whether it can.</returns>
    internal static bool Has(IDataSession session, DialectFeatures feature) => CanChange(session) && (session.Dialect.Features & feature) != 0;

    /// <summary>Reports whether an entry belongs to an attached ReactiveDB file, which has tables and views but no new indexes, sequences or functions.</summary>
    /// <param name="dialect">Rules of the source.</param>
    /// <param name="item">Entry, or null for the source.</param>
    /// <returns>Whether it does.</returns>
    internal static bool IsAttached(ISqlDialect dialect, CatalogItem? item) => item?.Database is not null && dialect == SqlDialects.Native;

    /// <summary>Explains why an entry cannot be changed.</summary>
    /// <param name="session">Source.</param>
    /// <param name="item">Entry, or null for the source.</param>
    /// <returns>The reason, or null when the entry can be changed.</returns>
    internal static string? Reason(IDataSession session, CatalogItem? item) => session switch
    {
        NativeSession { IsReadOnly: true } or ProviderSession { IsReadOnly: true } => "This database was opened for reading only, so its structure cannot be changed.",
        { Catalog: null } => "This source has no structure that can be changed.",
        _ when (session.Dialect.Features & DialectFeatures.Design) == 0 => "Data files and linked sources keep their own structure. Import the rows into a database to change it.",
        _ when item?.Subtype == CatalogEntries.ApplicationTable => "A .NET application created this table. Change its structure in that application.",
        _ when item is { IsReadOnly: true } => "This entry belongs to a database that was opened for reading only.",
        _ => null,
    };
}
