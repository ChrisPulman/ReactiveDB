// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Design;

/// <summary>Kinds of parts of a table definition, in the order in which they are shown.</summary>
internal enum DesignPart
{
    /// <summary>Description of the table.</summary>
    Table = 0,

    /// <summary>The columns.</summary>
    Columns = 1,

    /// <summary>Primary and unique keys.</summary>
    Keys = 2,

    /// <summary>References to other tables.</summary>
    References = 3,

    /// <summary>Conditions for every row.</summary>
    Checks = 4,

    /// <summary>The indexes.</summary>
    Indexes = 5,

    /// <summary>The triggers.</summary>
    Triggers = 6,

    /// <summary>Tables that refer to this one.</summary>
    ReferencedBy = 7,
}
