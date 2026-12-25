// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>One side of a comparison as the user selects it: a table, view or file of an open source, a pinned version of a table, or a query.</summary>
/// <param name="Session">Source of the rows.</param>
/// <param name="Item">Table, view or file, or null for a query.</param>
internal sealed record CompareInput(IDataSession Session, CatalogItem? Item)
{
    /// <summary>Gets the pinned version to read instead of the current one, or null.</summary>
    internal SnapshotPin? Pin { get; init; }

    /// <summary>Gets the query to run, or null for a table.</summary>
    internal RowsOffer? Query { get; init; }

    /// <summary>Gets the name of the table or of the query.</summary>
    internal string Name => Item?.Name ?? Query?.Name ?? string.Empty;

    /// <summary>Gets the name shown to the user. It has the schema and the kind of the source, because two schemas can have tables, and two servers databases, with the same name.</summary>
    internal string Label
    {
        get
        {
            var schema = Item?.Schema is { Length: > 0 } text and not NativeNames.DefaultSchema ? $"{text}." : string.Empty;
            var name = $"{schema}{Name} in {Session.Name} ({Session.Adapter})";
            return Pin is null ? name : $"{name}, {Pin.Name}";
        }
    }

    /// <summary>Creates the side for rows that a page shows. Rows of a whole table are compared as that table, so that they can be changed.</summary>
    /// <param name="offer">Rows.</param>
    /// <returns>Side.</returns>
    internal static CompareInput From(RowsOffer offer) => TransferSource.IsWhole(offer)
        ? new(offer.Session, offer.Relation)
        : new(offer.Session, null) { Query = offer };

    /// <summary>Reports whether another side has the same version of the same rows. Other details of a table, such as its number of rows, can differ.</summary>
    /// <param name="other">Other side.</param>
    /// <returns>Whether both are the same.</returns>
    internal bool IsSame(CompareInput other) => ReferenceEquals(Session, other.Session)
        && (Pin, Query, Item?.Database, Item?.Schema, Item?.Name) == (other.Pin, other.Query, other.Item?.Database, other.Item?.Schema, other.Item?.Name);
}
