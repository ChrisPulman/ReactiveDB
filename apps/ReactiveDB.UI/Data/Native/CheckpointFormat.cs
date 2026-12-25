// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Native;

/// <summary>The layout of a database file.</summary>
internal enum CheckpointFormat
{
    /// <summary>The smallest file, rewritten completely. Every version of ReactiveDB reads it.</summary>
    Compact = 0,

    /// <summary>Pages of 4 KiB with a checksum for each page.</summary>
    Paged = 1,

    /// <summary>Pages of 16 KiB of which only changed ones are written. Older versions of ReactiveDB cannot read it.</summary>
    Incremental = 2,
}
