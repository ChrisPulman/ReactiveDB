// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>The groups of facts read about tables, so that the explorer reads no more than it shows.</summary>
[Flags]
internal enum ModelParts
{
    /// <summary>No facts at all.</summary>
    None = 0,

    /// <summary>Sizes, comments and definitions.</summary>
    Tables = 1 << 0,

    /// <summary>Columns in order.</summary>
    Columns = 1 << 1,

    /// <summary>Primary keys and unique constraints.</summary>
    Keys = 1 << 2,

    /// <summary>References to other tables.</summary>
    ForeignKeys = 1 << 3,

    /// <summary>Row conditions.</summary>
    Checks = 1 << 4,

    /// <summary>Indexes other than keys.</summary>
    Indexes = 1 << 5,

    /// <summary>Triggers and their text.</summary>
    Triggers = 1 << 6,

    /// <summary>Everything shown below a table.</summary>
    Contents = Columns | Keys | ForeignKeys | Checks | Indexes | Triggers,

    /// <summary>The complete definition.</summary>
    All = Tables | Contents,
}
