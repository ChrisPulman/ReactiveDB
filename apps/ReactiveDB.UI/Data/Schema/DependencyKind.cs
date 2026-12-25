// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>How one catalog entry refers to another.</summary>
internal enum DependencyKind
{
    /// <summary>A foreign key points to it, or a column belongs to one.</summary>
    ForeignKey = 0,

    /// <summary>A view reads it.</summary>
    View = 1,

    /// <summary>A default value uses it.</summary>
    Default = 2,

    /// <summary>A trigger of another table mentions it.</summary>
    Trigger = 3,

    /// <summary>A function or procedure mentions it.</summary>
    Routine = 4,

    /// <summary>Another table is a partition of it or inherits from it.</summary>
    Inheritance = 5,

    /// <summary>A key contains the column.</summary>
    Key = 6,

    /// <summary>A row condition uses the column.</summary>
    Check = 7,

    /// <summary>An index contains the column.</summary>
    Index = 8,

    /// <summary>A computed column uses the column.</summary>
    Computed = 9,
}
