// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Sync;

/// <summary>Known change properties.</summary>
internal enum SyncJsonProperty
{
    /// <summary>An ignored forward-compatible field.</summary>
    Unknown = 0,

    /// <summary>Origin identity.</summary>
    Replica = 1,

    /// <summary>Origin sequence.</summary>
    Sequence = 2,

    /// <summary>Lamport clock.</summary>
    Clock = 3,

    /// <summary>Application key.</summary>
    Key = 4,

    /// <summary>Opaque value.</summary>
    Value = 5,

    /// <summary>Deletion marker.</summary>
    Deleted = 6,
}
