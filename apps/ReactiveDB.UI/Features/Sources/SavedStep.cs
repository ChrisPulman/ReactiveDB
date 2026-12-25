// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Features.Sources;

/// <summary>What the user wants to do with a saved connection.</summary>
internal enum SavedStep
{
    /// <summary>Connects to the server.</summary>
    Connect = 0,

    /// <summary>Changes the settings.</summary>
    Edit = 1,

    /// <summary>Creates another connection with the same settings.</summary>
    Duplicate = 2,

    /// <summary>Forgets the settings.</summary>
    Remove = 3,
}
