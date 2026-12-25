// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data;

/// <summary>Facts about a column that the explorer shows as badges.</summary>
[Flags]
internal enum ColumnTraits
{
    /// <summary>An ordinary optional column.</summary>
    None = 0,

    /// <summary>Missing values are rejected.</summary>
    Required = 1 << 0,

    /// <summary>Part of the primary key.</summary>
    PrimaryKey = 1 << 1,

    /// <summary>Part of a unique constraint.</summary>
    Unique = 1 << 2,

    /// <summary>Refers to another table.</summary>
    ForeignKey = 1 << 3,
}
