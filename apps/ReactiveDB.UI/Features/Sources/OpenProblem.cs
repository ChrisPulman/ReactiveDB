// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Features.Sources;

/// <summary>Why a database file could not be opened, when there are ways to continue.</summary>
internal enum OpenProblem
{
    /// <summary>The database was opened.</summary>
    None = 0,

    /// <summary>The user canceled a question.</summary>
    Canceled = 1,

    /// <summary>Another program has the database open.</summary>
    InUse = 2,

    /// <summary>The files are damaged.</summary>
    Damaged = 3,

    /// <summary>This program may not write beside the database.</summary>
    Protected = 4,
}
