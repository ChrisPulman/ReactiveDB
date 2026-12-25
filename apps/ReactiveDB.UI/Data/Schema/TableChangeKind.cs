// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Changes to a table, in the order in which they are applied.</summary>
internal enum TableChangeKind
{
    /// <summary>The table gets another name or schema.</summary>
    RenameTable = 0,

    /// <summary>A reference is removed.</summary>
    DropForeignKey = 1,

    /// <summary>A row condition is removed.</summary>
    DropCheck = 2,

    /// <summary>An index is removed.</summary>
    DropIndex = 3,

    /// <summary>A primary key or unique constraint is removed.</summary>
    DropKey = 4,

    /// <summary>A column is removed.</summary>
    DropColumn = 5,

    /// <summary>A column gets another name.</summary>
    RenameColumn = 6,

    /// <summary>A column gets another type, default or requirement.</summary>
    ChangeColumn = 7,

    /// <summary>A column is added.</summary>
    AddColumn = 8,

    /// <summary>The columns get another order.</summary>
    MoveColumns = 9,

    /// <summary>A primary key or unique constraint gets another name.</summary>
    RenameKey = 10,

    /// <summary>A primary key or unique constraint is added.</summary>
    AddKey = 11,

    /// <summary>A row condition gets another name.</summary>
    RenameCheck = 12,

    /// <summary>A row condition is added.</summary>
    AddCheck = 13,

    /// <summary>An index gets another name.</summary>
    RenameIndex = 14,

    /// <summary>An index is added.</summary>
    AddIndex = 15,

    /// <summary>A reference gets another name.</summary>
    RenameForeignKey = 16,

    /// <summary>A reference is added.</summary>
    AddForeignKey = 17,
}
