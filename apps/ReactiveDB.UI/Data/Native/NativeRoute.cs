// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Native;

/// <summary>The part of ReactiveDB that has to run a statement.</summary>
internal enum NativeRoute
{
    /// <summary>The connection of the editor, which knows its attachments and current schema.</summary>
    Connection = 0,

    /// <summary>The database itself, because a connection rejects or ignores the statement.</summary>
    Database = 1,

    /// <summary>The database itself, and never inside a transaction.</summary>
    Maintenance = 2,

    /// <summary>A query that reads local files.</summary>
    Files = 3,

    /// <summary>A selection of the current database or schema.</summary>
    Use = 4,

    /// <summary>An attachment.</summary>
    Attach = 5,

    /// <summary>The end of an attachment.</summary>
    Detach = 6,

    /// <summary>A prepared statement.</summary>
    Execute = 7,

    /// <summary>The start of a transaction.</summary>
    Begin = 8,

    /// <summary>The successful end of a transaction.</summary>
    Commit = 9,

    /// <summary>The abandoned end of a transaction.</summary>
    Rollback = 10,

    /// <summary>A mark inside a transaction.</summary>
    Savepoint = 11,
}
