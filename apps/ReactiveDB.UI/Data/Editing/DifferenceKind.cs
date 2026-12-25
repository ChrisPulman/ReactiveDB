// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Editing;

/// <summary>Differences between two relations.</summary>
internal enum DifferenceKind
{
    /// <summary>Only the right relation has the row.</summary>
    Added = 0,

    /// <summary>Only the left relation has the row.</summary>
    Removed = 1,

    /// <summary>Both have the row with different values.</summary>
    Changed = 2,
}
