// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Views;

/// <summary>Parts of a grid that have their own context menu.</summary>
internal enum GridTargetKind
{
    /// <summary>A value.</summary>
    Cell = 0,

    /// <summary>A row number.</summary>
    Row = 1,

    /// <summary>A column name.</summary>
    Header = 2,
}
