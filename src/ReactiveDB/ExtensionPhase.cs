// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Stage in which an extension operation failed.</summary>
public enum ExtensionPhase
{
    /// <summary>LOAD was running.</summary>
    Activation = 0,

    /// <summary>A statement was being bound.</summary>
    Binding = 1,

    /// <summary>A callback or a granted service was running.</summary>
    Execution = 2,

    /// <summary>An object that belongs to an extension was read or written.</summary>
    Storage = 3,
}
