// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State;

/// <summary>What the name in a failure stands for.</summary>
internal enum NameKind
{
    /// <summary>The failure names nothing that can be corrected.</summary>
    None = 0,

    /// <summary>A table, view, column or schema.</summary>
    Object = 1,

    /// <summary>A word of the SQL language.</summary>
    Keyword = 2,

    /// <summary>A place in the statement without a suggestion.</summary>
    Place = 3,
}
