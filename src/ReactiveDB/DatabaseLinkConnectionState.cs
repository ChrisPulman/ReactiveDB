// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>The lifecycle of a reconnecting database link.</summary>
public enum DatabaseLinkConnectionState
{
    /// <summary>No connection has been started.</summary>
    Disconnected = 0,
    /// <summary>The initial connection is being established.</summary>
    Connecting = 1,
    /// <summary>A physical connection is available.</summary>
    Connected = 2,
    /// <summary>A transport failure is being recovered.</summary>
    Reconnecting = 3,
    /// <summary>A terminal connection error occurred.</summary>
    Faulted = 4,
    /// <summary>The link has been disposed.</summary>
    Disposed = 5,
}
