// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Views;

/// <summary>Editing state of a cell.</summary>
internal enum CellMark
{
    /// <summary>The value is stored.</summary>
    Normal = 0,

    /// <summary>The value was changed and not saved.</summary>
    Changed = 1,

    /// <summary>The value cannot be saved.</summary>
    Invalid = 2,
}
