// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State;

/// <summary>The parts of a clean-up.</summary>
internal enum CleanUpStep
{
    /// <summary>Nothing can be done now.</summary>
    None = 0,

    /// <summary>Remove unneeded objects in the background.</summary>
    Collect = 1,

    /// <summary>Compact the memory.</summary>
    Compact = 2,

    /// <summary>Release what the first step has emptied.</summary>
    Finish = 3,
}
