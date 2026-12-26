// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Execution channel for one script statement.</summary>
internal enum SqlScriptKind
{
    /// <summary>Control, session command or mutation.</summary>
    Command = 0,

    /// <summary>Row stream.</summary>
    Query = 1,

    /// <summary>Projected mutation.</summary>
    Returning = 2,

    /// <summary>Prepared statement resolved in execution order.</summary>
    Execute = 3,
}
