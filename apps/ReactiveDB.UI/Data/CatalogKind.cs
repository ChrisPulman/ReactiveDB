// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data;

/// <summary>Kinds of entries shown in the source explorer.</summary>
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

    /// <summary>A group of entries of one kind, described by <see cref="CatalogItem.Contents"/>.</summary>
    Folder = 5,

    /// <summary>A primary key or unique constraint.</summary>
    Key = 6,

    /// <summary>A reference to another table.</summary>
    ForeignKey = 7,

    /// <summary>A row condition.</summary>
    Check = 8,

    /// <summary>An index.</summary>
    Index = 9,

    /// <summary>Code that runs when a table changes.</summary>
    Trigger = 10,

    /// <summary>A number generator.</summary>
    Sequence = 11,

    /// <summary>A stored function, procedure or macro.</summary>
    Routine = 12,

    /// <summary>An attached database, or another database on the same server.</summary>
    Database = 13,

    /// <summary>A named operation offered by a database link.</summary>
    Operation = 14,
}
