// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Native;

/// <summary>The value type shared by every row of an application table. Wider types follow narrower ones.</summary>
internal enum ApplicationFieldType
{
    /// <summary>No value was found.</summary>
    None = 0,

    /// <summary>True or false.</summary>
    Boolean = 1,

    /// <summary>Whole numbers of 32 bits.</summary>
    Integer = 2,

    /// <summary>Whole numbers of 64 bits.</summary>
    Long = 3,

    /// <summary>Exact numbers.</summary>
    Decimal = 4,

    /// <summary>Approximate numbers.</summary>
    Real = 5,

    /// <summary>Text, or the JSON text of lists, objects and mixed values.</summary>
    Text = 6,
}
