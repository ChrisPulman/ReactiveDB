// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Views;

/// <summary>Expansion state of an explorer entry.</summary>
internal enum NodeState
{
    /// <summary>Children are hidden.</summary>
    Collapsed = 0,

    /// <summary>Children are being read.</summary>
    Loading = 1,

    /// <summary>Children are visible.</summary>
    Expanded = 2,

    /// <summary>Children could not be read.</summary>
    Failed = 3,
}
