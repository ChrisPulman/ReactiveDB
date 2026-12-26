// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Progress within one select-list item.</summary>
internal enum SqlSelectState
{
    /// <summary>Outside a select list.</summary>
    Idle = 0,

    /// <summary>An operand is expected.</summary>
    Operand = 1,

    /// <summary>The expression can end here.</summary>
    Complete = 2,

    /// <summary>A possible alias follows a complete expression.</summary>
    Pending = 3,

    /// <summary>The item cannot take an alias without AS.</summary>
    Closed = 4,
}
