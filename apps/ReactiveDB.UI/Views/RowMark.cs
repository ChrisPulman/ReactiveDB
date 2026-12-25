// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Views;

/// <summary>Editing state of a row.</summary>
internal enum RowMark
{
    /// <summary>The row is stored.</summary>
    Normal = 0,

    /// <summary>The row was added and not saved.</summary>
    New = 1,

    /// <summary>The row will be removed when the changes are saved.</summary>
    Deleted = 2,
}
