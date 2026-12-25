// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State;

/// <summary>The clean-ups that can follow large work.</summary>
internal enum CleanUp
{
    /// <summary>No clean-up.</summary>
    None = 0,

    /// <summary>The one right after the work.</summary>
    First = 1,

    /// <summary>The one after the runtime has given up the arrays that it lent out.</summary>
    Late = 2,

    /// <summary>The one that waits until nobody uses the application.</summary>
    Away = 3,
}
