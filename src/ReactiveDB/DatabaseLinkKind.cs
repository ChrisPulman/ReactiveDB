// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Wire codes after a successful reactive upgrade.</summary>
internal enum DatabaseLinkKind
{
    /// <summary>Start a named observation.</summary>
    Subscribe = 1,

    /// <summary>Stop a named observation.</summary>
    Unsubscribe = 2,

    /// <summary>Execute a command or query once.</summary>
    Execute = 3,

    /// <summary>Request a heartbeat reply.</summary>
    Ping = 4,

    /// <summary>Return a one-shot result.</summary>
    Result = 5,

    /// <summary>First complete query result.</summary>
    Snapshot = 6,

    /// <summary>Replacement query result.</summary>
    Update = 7,

    /// <summary>Authorization failed.</summary>
    Denied = 8,

    /// <summary>Operation failed.</summary>
    Error = 9,

    /// <summary>End of observation.</summary>
    Completed = 10,

    /// <summary>Heartbeat response.</summary>
    Pong = 11,
}
