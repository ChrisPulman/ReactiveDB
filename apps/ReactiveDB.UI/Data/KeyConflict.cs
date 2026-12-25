// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data;

/// <summary>What happens to a stored row whose key already exists.</summary>
internal enum KeyConflict
{
    /// <summary>Storing stops and nothing is kept.</summary>
    Stop = 0,

    /// <summary>The existing row is kept.</summary>
    Skip = 1,

    /// <summary>The existing row receives the new values.</summary>
    Update = 2,
}
