// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Purpose of an encrypted file, bound to every page.</summary>
internal enum ProtectedRole
{
    /// <summary>Not a valid stored role.</summary>
    None = 0,

    /// <summary>Checkpoint or backup with a key envelope.</summary>
    Checkpoint = 1,

    /// <summary>Journal segment of one commit.</summary>
    Journal = 2,
}
