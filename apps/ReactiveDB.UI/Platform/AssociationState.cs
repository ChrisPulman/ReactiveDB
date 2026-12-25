// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Platform;

/// <summary>Describes the outcome of changing the file association.</summary>
internal enum AssociationState
{
    /// <summary>The association was written or updated.</summary>
    Registered = 0,

    /// <summary>The association already names this application.</summary>
    AlreadyRegistered = 1,

    /// <summary>The association was removed.</summary>
    Removed = 2,

    /// <summary>This process or operating system cannot own an association.</summary>
    Unsupported = 3,

    /// <summary>The association could not be changed.</summary>
    Failed = 4,
}
