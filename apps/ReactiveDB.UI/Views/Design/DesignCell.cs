// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Views.Design;

/// <summary>Places of one column line, from left to right.</summary>
[Flags]
internal enum DesignCell
{
    /// <summary>No place.</summary>
    None = 0,

    /// <summary>Whether the column belongs to the primary key.</summary>
    Key = 1 << 0,

    /// <summary>The name.</summary>
    Name = 1 << 1,

    /// <summary>The type.</summary>
    Type = 1 << 2,

    /// <summary>Whether a value is needed.</summary>
    Required = 1 << 3,

    /// <summary>Default value.</summary>
    Default = 1 << 4,

    /// <summary>Whether values may occur only once.</summary>
    Unique = 1 << 5,

    /// <summary>The description.</summary>
    Comment = 1 << 6,

    /// <summary>Menu with the other settings.</summary>
    More = 1 << 7,
}
