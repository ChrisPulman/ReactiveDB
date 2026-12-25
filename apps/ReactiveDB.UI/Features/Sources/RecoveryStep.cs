// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Features.Sources;

/// <summary>What the user can do about a damaged database.</summary>
internal enum RecoveryStep
{
    /// <summary>Saves the newest readable version as a new database.</summary>
    Recover = 0,

    /// <summary>Finds the versions that can be read.</summary>
    Check = 1,

    /// <summary>Writes a backup to a new database.</summary>
    Restore = 2,

    /// <summary>Opens the database again.</summary>
    Retry = 3,
}
